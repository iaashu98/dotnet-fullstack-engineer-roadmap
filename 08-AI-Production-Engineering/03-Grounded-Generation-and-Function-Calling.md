AI_RAG_PHASE2_IMPLEMENTATION_GUIDE.txt
FILE PART 3 OF 5


=========================================
SECTION 5 -- GROUNDED GENERATION
=========================================

This section connects the retrieval pipeline (Section 4) with the
LLM completion service (Section 2) to build the full RAG endpoint.
The user sends a question, documents are retrieved, context is
injected, and the LLM generates a grounded response.


5.1 Prompt Template Structure
------------------------------

A production RAG prompt has three layers, each with a specific
purpose:

    LAYER 1: SYSTEM PROMPT (Defines the AI's identity and rules)
    LAYER 2: CONTEXT BLOCK (Injected retrieved documents)
    LAYER 3: USER QUESTION (The actual user query)

Here is a production-quality system prompt:

    private const string SystemPrompt = @"
    You are a technical assistant for Acme Corporation.
    Your role is to answer questions accurately based ONLY on the
    provided context documents.

    RULES:
    1. Answer ONLY using information found in the context documents.
    2. If the context does not contain enough information to answer
       the question, respond with: 'I do not have enough information
       in the available documentation to answer this question.'
    3. Do NOT use your training knowledge to supplement the answer.
    4. Do NOT make assumptions beyond what the documents state.
    5. When referencing information, cite the source document.
    6. Be concise and precise.
    7. If the question is ambiguous, ask for clarification.
    8. Respond in the same language as the user's question.";

Why each rule exists:

    Rule 1 (ONLY context): Without this, the model freely mixes
    context data with training data. You lose the grounding
    guarantee that makes RAG valuable.

    Rule 2 (explicit fallback): Without this, the model tries to
    be helpful by guessing. In production, a confident wrong answer
    is worse than admitting uncertainty.

    Rule 3 (no training knowledge): Reinforces Rule 1. Models
    have a strong tendency to supplement with training data even
    when instructed otherwise. Stating it twice is intentional.

    Rule 4 (no assumptions): Prevents the model from inferring
    unstated conclusions. If the document says "response time is
    under 200ms," the model should not infer "therefore it meets
    SLA requirements" unless the SLA is also in the context.

    Rule 5 (citations): Enables verification. The user can check
    the source document. This builds trust and catches
    hallucination.

    Rule 6 (concise): Without this, models tend to generate overly
    verbose responses that pad the answer with unnecessary context.

    Rule 7 (clarification): Prevents the model from guessing what
    an ambiguous question means and answering the wrong
    interpretation.


5.2 Context Injection Format
------------------------------

How you format the retrieved documents in the prompt significantly
affects response quality.

    BAD FORMAT (flat concatenation):
        "Context: doc1 content doc2 content doc3 content"

    Problem: The model cannot distinguish where one document ends
    and another begins. It merges information incorrectly.

    GOOD FORMAT (structured with separators and metadata):

    private string FormatContext(
        IReadOnlyList<RetrievedDocument> documents)
    {
        var sb = new StringBuilder();
        sb.AppendLine("CONTEXT DOCUMENTS:");
        sb.AppendLine("==================");

        for (int i = 0; i < documents.Count; i++)
        {
            var doc = documents[i];
            var sourceName = doc.Metadata
                .GetValueOrDefault("file_name", "Unknown");
            var section = doc.Metadata
                .GetValueOrDefault("section_title", "");

            sb.AppendLine();
            sb.AppendLine($"[Document {i + 1}]");
            sb.AppendLine($"Source: {sourceName}");

            if (!string.IsNullOrEmpty(section))
            {
                sb.AppendLine($"Section: {section}");
            }

            sb.AppendLine($"Relevance: {doc.SimilarityScore:P0}");
            sb.AppendLine("---");
            sb.AppendLine(doc.Content);
            sb.AppendLine("---");
        }

        sb.AppendLine();
        sb.AppendLine("==================");
        sb.AppendLine("END OF CONTEXT DOCUMENTS");

        return sb.ToString();
    }

Why this format works:

    Numbered documents: The model can reference "Document 1" or
    "Document 3" in citations.

    Source metadata: Gives the model (and therefore the user)
    traceability to the original file and section.

    Clear separators (---): Prevents the model from blending
    content across documents.

    "END OF CONTEXT DOCUMENTS" marker: Clearly delineates where
    context ends and the user question begins. Without this, the
    model might treat the user question as part of the context.


5.3 The Complete ChatService (RAG Orchestrator)
-------------------------------------------------

This is the central Application Layer service that orchestrates the
entire RAG pipeline:

    public sealed class ChatService : IChatService
    {
        private readonly IEmbeddingService _embeddingService;
        private readonly IRetrievalService _retrievalService;
        private readonly ICompletionService _completionService;
        private readonly ILogger<ChatService> _logger;
        private readonly ChatOptions _options;

        private const string SystemPrompt = @"
        You are a technical assistant for Acme Corporation.
        Answer questions ONLY using the provided context documents.
        If the context does not contain enough information, say:
        'I do not have enough information to answer this question.'
        Cite source documents by name when referencing information.
        Be concise and precise.";

        public ChatService(
            IEmbeddingService embeddingService,
            IRetrievalService retrievalService,
            ICompletionService completionService,
            IOptions<ChatOptions> options,
            ILogger<ChatService> logger)
        {
            _embeddingService = embeddingService;
            _retrievalService = retrievalService;
            _completionService = completionService;
            _options = options.Value;
            _logger = logger;
        }

        public async Task<ChatResponse> AskAsync(
            string question,
            string tenantId,
            CancellationToken cancellationToken = default)
        {
            var stopwatch = Stopwatch.StartNew();

            // =========================================
            // STEP 1: RETRIEVE RELEVANT DOCUMENTS
            // =========================================
            var retrievalOptions = new RetrievalOptions
            {
                TopK = _options.MaxDocuments,
                MinimumSimilarity = _options.MinSimilarity,
                MetadataFilters = new Dictionary<string, string>
                {
                    ["tenant_id"] = tenantId
                }
            };

            var documents = await _retrievalService.RetrieveAsync(
                question, retrievalOptions, cancellationToken);

            _logger.LogInformation(
                "Retrieved {Count} documents for query. "
                + "Top score: {TopScore:F3}",
                documents.Count,
                documents.FirstOrDefault()?.SimilarityScore ?? 0);

            // =========================================
            // STEP 2: HANDLE NO RESULTS
            // =========================================
            if (documents.Count == 0)
            {
                _logger.LogWarning(
                    "No relevant documents found for query: "
                    + "{Query}", question);

                return new ChatResponse
                {
                    Answer = "I do not have enough information in "
                        + "the available documentation to answer "
                        + "this question.",
                    Sources = Array.Empty<SourceReference>(),
                    TokensUsed = 0,
                    Latency = stopwatch.Elapsed,
                    RetrievedDocumentCount = 0
                };
            }

            // =========================================
            // STEP 3: BUILD CONTEXT (with size control)
            // =========================================
            var contextBudget = _options.MaxContextTokens;
            var includedDocs = new List<RetrievedDocument>();
            var currentTokens = 0;

            foreach (var doc in documents)
            {
                var docTokens = EstimateTokenCount(doc.Content);
                if (currentTokens + docTokens > contextBudget)
                    break;
                includedDocs.Add(doc);
                currentTokens += docTokens;
            }

            var context = FormatContext(includedDocs);

            // =========================================
            // STEP 4: CALL LLM WITH GROUNDED PROMPT
            // =========================================
            var completionRequest = new CompletionRequest
            {
                SystemPrompt = SystemPrompt,
                UserMessage = question,
                Context = context,
                Temperature = 0.1,
                MaxTokens = _options.MaxResponseTokens
            };

            var result = await _completionService.CompleteAsync(
                completionRequest, cancellationToken);

            stopwatch.Stop();

            // =========================================
            // STEP 5: BUILD RESPONSE WITH METADATA
            // =========================================
            var sources = includedDocs.Select(d => new SourceReference
            {
                DocumentId = d.SourceId,
                FileName = d.Metadata
                    .GetValueOrDefault("file_name", "Unknown"),
                SimilarityScore = d.SimilarityScore
            }).ToList();

            _logger.LogInformation(
                "RAG complete: {InputTokens} input tokens, "
                + "{OutputTokens} output tokens, "
                + "{Latency}ms total latency",
                result.InputTokens,
                result.OutputTokens,
                stopwatch.ElapsedMilliseconds);

            return new ChatResponse
            {
                Answer = result.Text,
                Sources = sources,
                TokensUsed = result.InputTokens + result.OutputTokens,
                Latency = stopwatch.Elapsed,
                RetrievedDocumentCount = includedDocs.Count
            };
        }

        private static int EstimateTokenCount(string text)
        {
            return text.Length / 4;
        }
    }

Why this orchestration matters:

    Single responsibility: ChatService owns the RAG workflow. It
    does not know HOW embedding, retrieval, or completion work. It
    only knows the ORDER and the DECISIONS between steps.

    Testability: You can test every decision branch by injecting
    mocks. Test the "no results" path by having the mock retrieval
    service return an empty list. Test the "context overflow" path
    by returning many large documents. Test the "normal" path by
    returning well-scored documents.

    Observability: Every step is logged with structured fields.
    You can trace the exact flow: retrieved 4 documents, included
    3 after budget filter, used 1,730 input tokens, generated
    response in 3,200ms.


5.4 Limiting Hallucination Through Prompt Design
--------------------------------------------------

Beyond the system prompt rules, these techniques further reduce
hallucination:

    TECHNIQUE 1: EXPLICIT CONTEXT BOUNDARY
    Add "Do not use any information not present in the context
    documents above" at the end of the context block. Repeating
    the constraint at the boundary reinforces it.

    TECHNIQUE 2: CHAIN-OF-THOUGHT GROUNDING
    Add: "Before answering, identify which context document(s)
    contain the relevant information. Then formulate your answer
    based on those specific passages."

    This forces the model to explicitly link its answer to source
    material. If no document is relevant, the model is more likely
    to say so instead of fabricating an answer.

    TECHNIQUE 3: CONFIDENCE SIGNAL
    Add: "At the end of your response, add a confidence level:
    HIGH if the answer is directly stated in the context,
    MEDIUM if you inferred the answer from context,
    LOW if the context only partially addresses the question."

    This gives you a machine-parseable signal that your
    post-processing layer can use for quality control.

    TECHNIQUE 4: NEGATIVE INSTRUCTION STACKING
    Instead of only saying what to do, also say what NOT to do:
    "Do NOT guess. Do NOT speculate. Do NOT provide examples
    that are not in the context. Do NOT explain concepts that
    the context does not cover."

    Models respond well to explicit prohibitions. This reduces
    the tendency to "be helpful" by inventing information.


5.5 Enforcing Structured Output
---------------------------------

For API responses, you may need the LLM to return structured data
instead of free-form text:

    System prompt addition for JSON output:

    "Respond ONLY with a valid JSON object in this exact format:
    {
        \"answer\": \"Your answer text here\",
        \"confidence\": \"HIGH or MEDIUM or LOW\",
        \"sources_used\": [\"document name 1\", \"document name 2\"],
        \"needs_clarification\": true or false
    }
    Do not include any text before or after the JSON object.
    Do not use markdown code fences around the JSON."

    Post-processing to handle non-compliance:

    var rawResponse = result.Text.Trim();

    // Some models wrap JSON in code fences despite being told not to
    if (rawResponse.StartsWith("```"))
    {
        rawResponse = rawResponse
            .Replace("```json", "")
            .Replace("```", "")
            .Trim();
    }

    try
    {
        var structured = JsonSerializer.Deserialize<StructuredAnswer>(
            rawResponse);
        // Use structured response
    }
    catch (JsonException ex)
    {
        _logger.LogWarning(ex,
            "LLM returned non-JSON response: {Response}",
            rawResponse);
        // Fallback: treat raw text as the answer
    }

Why the fallback exists:

    LLMs are probabilistic. Even with explicit instructions, they
    occasionally return malformed JSON or add commentary around it.
    Your system MUST handle this gracefully. A JsonException should
    never cause a 500 error to the end user. Degrade to using the
    raw text instead.

    This is fundamentally different from calling a typed API. You
    are dealing with a system that MIGHT comply with your output
    format. Design accordingly.


5.6 Context Window Budget Control
------------------------------------

A context window budget prevents prompt overflow:

    public sealed class ChatOptions
    {
        // Max tokens for retrieved context
        public int MaxContextTokens { get; set; } = 3000;

        // Max tokens for LLM response
        public int MaxResponseTokens { get; set; } = 1024;

        // Max documents to retrieve
        public int MaxDocuments { get; set; } = 5;

        // Minimum similarity score
        public double MinSimilarity { get; set; } = 0.75;
    }

The budget equation:

    Total tokens available = Model's context window (e.g., 200,000)

    Allocation:
    System prompt:      ~200 tokens (fixed)
    Context documents:  ~3,000 tokens (configurable)
    User question:      ~50-200 tokens (variable)
    Response:           ~1,024 tokens (configurable)
    Safety margin:      ~500 tokens

    Total used:         ~4,774 tokens out of 200,000

    This leaves massive headroom. However, more context is NOT
    always better. Research shows that models can lose focus with
    very long contexts (the "lost in the middle" phenomenon --
    information in the middle of a long context gets less
    attention than information at the beginning or end).

    3,000 context tokens (roughly 3-5 document chunks of 400
    tokens each) is a practical starting point that balances
    comprehensiveness with focus.


=========================================
SECTION 5 DELIVERABLE
=========================================

At this point you have:
    - Production-quality system prompt with grounding rules
    - Structured context injection with document separators
    - Complete ChatService orchestrating the full RAG pipeline
    - Hallucination reduction techniques
    - Structured output enforcement with graceful fallback
    - Context window budget management

The RAG pipeline is fully functional:
User question -> Retrieve -> Format context -> Ground LLM -> Response


=========================================
SECTION 6 -- PLUGIN AND FUNCTION CALLING
=========================================


6.1 What Plugins Do In Practice
---------------------------------

A plugin exposes your C# functions to the LLM so it can call them
during a conversation. This bridges the gap between language
understanding and application logic.

Without plugins, the LLM can only work with text you put in the
prompt. With plugins, the LLM can:

    - Look up a customer record from your database
    - Check current inventory levels
    - Calculate a shipping estimate
    - Call an internal API
    - Perform a mathematical calculation

The LLM decides WHEN to call a function based on the user's
question. It does NOT execute the function directly -- the Semantic
Kernel intercepts the request, calls YOUR code, and feeds the
result back to the LLM.


6.2 Creating a Semantic Kernel Plugin
---------------------------------------

A plugin is a regular C# class with methods decorated by the
KernelFunction attribute:

    public sealed class OrderPlugin
    {
        private readonly IOrderRepository _orderRepository;
        private readonly ILogger<OrderPlugin> _logger;

        public OrderPlugin(
            IOrderRepository orderRepository,
            ILogger<OrderPlugin> logger)
        {
            _orderRepository = orderRepository;
            _logger = logger;
        }

        [KernelFunction("get_order_status")]
        [Description("Gets the current status of a customer order "
            + "by order ID. Returns the order status, estimated "
            + "delivery date, and tracking number if available.")]
        public async Task<string> GetOrderStatusAsync(
            [Description("The order ID to look up, "
                + "e.g., ORD-12345")] string orderId)
        {
            _logger.LogInformation(
                "Plugin: Looking up order {OrderId}", orderId);

            var order = await _orderRepository
                .GetByIdAsync(orderId);

            if (order is null)
            {
                return $"No order found with ID {orderId}.";
            }

            return $"Order {orderId}: Status={order.Status}, "
                + $"EstimatedDelivery={order.EstimatedDelivery:yyyy-MM-dd}, "
                + $"Tracking={order.TrackingNumber ?? "Not yet assigned"}";
        }

        [KernelFunction("get_recent_orders")]
        [Description("Gets the most recent orders for a customer. "
            + "Returns a list of order IDs, dates, and statuses.")]
        public async Task<string> GetRecentOrdersAsync(
            [Description("The customer ID")] string customerId,
            [Description("Maximum number of orders to return, "
                + "defaults to 5")] int limit = 5)
        {
            _logger.LogInformation(
                "Plugin: Getting recent orders for customer "
                + "{CustomerId}", customerId);

            var orders = await _orderRepository
                .GetRecentByCustomerAsync(customerId, limit);

            if (!orders.Any())
            {
                return $"No orders found for customer {customerId}.";
            }

            var orderList = orders.Select(o =>
                $"  {o.Id}: {o.Date:yyyy-MM-dd} - {o.Status}");

            return $"Recent orders for {customerId}:\n"
                + string.Join("\n", orderList);
        }
    }

Line-by-line explanation:

    [KernelFunction("get_order_status")]: Registers this method
    as a callable function. The string name is what the LLM sees
    and references when deciding to call the function.

    [Description("Gets the current status...")]: This is CRITICAL.
    The LLM reads this description to decide whether this function
    is relevant to the user's question. A vague description leads
    to wrong function calls. A precise description leads to
    accurate tool use.

    Parameter descriptions: The LLM uses these to understand what
    values to extract from the user's question and pass as
    arguments. Without parameter descriptions, the LLM guesses
    what each parameter expects.

    Return type is string: Plugin results are passed back to the
    LLM as text in the conversation. The LLM then incorporates
    this information into its response. Returning a formatted
    string (not a complex object) ensures the LLM can understand
    the result.

Why descriptions are architecturally important:

    The description is the CONTRACT between your code and the LLM.
    It is the equivalent of API documentation for a REST endpoint.
    If the description says "Gets order status by order ID" but
    the user asks "What is the tracking number for my last order?"
    the LLM might not realize this function can help because
    "tracking number" is not mentioned.

    Better description: "Gets the current status of a customer
    order by order ID. Returns the order status, estimated delivery
    date, and tracking number if available."

    Now the LLM knows this function returns tracking numbers.


6.3 Registering Plugins with the Kernel
-----------------------------------------

    // In AIServiceRegistration.cs
    public static IServiceCollection AddAIPlugins(
        this IServiceCollection services)
    {
        services.AddScoped<OrderPlugin>();
        services.AddScoped<InventoryPlugin>();
        return services;
    }

    // When creating the Kernel for a request
    public sealed class PluginKernelFactory
    {
        private readonly IServiceProvider _serviceProvider;

        public PluginKernelFactory(IServiceProvider serviceProvider)
        {
            _serviceProvider = serviceProvider;
        }

        public Kernel CreateKernelWithPlugins()
        {
            var kernel = _serviceProvider
                .GetRequiredService<Kernel>();

            // Import plugins from DI
            var orderPlugin = _serviceProvider
                .GetRequiredService<OrderPlugin>();
            kernel.ImportPluginFromObject(orderPlugin, "orders");

            var inventoryPlugin = _serviceProvider
                .GetRequiredService<InventoryPlugin>();
            kernel.ImportPluginFromObject(inventoryPlugin,
                "inventory");

            return kernel;
        }
    }

    Why "orders" and "inventory" as plugin names: These names
    become namespaces for the functions. The LLM sees
    "orders-get_order_status" and "inventory-check_stock". This
    helps the LLM understand the organizational context of each
    function.


6.4 The Function Calling Lifecycle
------------------------------------

When the Kernel has auto function calling enabled, this is what
happens internally:

    STEP 1: User sends "What is the status of order ORD-789?"

    STEP 2: The Kernel sends the user message to the LLM along
    with descriptions of all registered plugin functions.

    STEP 3: The LLM analyzes the question and returns a TOOL CALL
    response (not a text response):
        {
            "function": "orders-get_order_status",
            "arguments": { "orderId": "ORD-789" }
        }

    STEP 4: The Kernel intercepts this tool call. It locates the
    OrderPlugin.GetOrderStatusAsync method. It calls it with
    orderId = "ORD-789".

    STEP 5: The method queries your database and returns:
    "Order ORD-789: Status=Shipped, EstimatedDelivery=2025-12-20,
    Tracking=1Z999AA1012345678"

    STEP 6: The Kernel sends this result back to the LLM as a
    function result message in the conversation history.

    STEP 7: The LLM generates the final response:
    "Your order ORD-789 has been shipped. The estimated delivery
    date is December 20, 2025. Your tracking number is
    1Z999AA1012345678."

    STEP 8: The Kernel returns the final text response.

Enabling automatic function calling:

    var settings = new PromptExecutionSettings
    {
        FunctionChoiceBehavior = FunctionChoiceBehavior.Auto()
    };

    var result = await kernel
        .GetRequiredService<IChatCompletionService>()
        .GetChatMessageContentAsync(
            chatHistory,
            settings,
            kernel,
            cancellationToken);

    FunctionChoiceBehavior.Auto(): The LLM decides whether to call
    functions. It might call zero, one, or multiple functions
    before generating a text response. The Kernel manages the
    entire loop automatically.

    This is the Saga pattern from distributed systems. The LLM is
    the saga orchestrator. The plugins are the participating
    services. The Kernel is the saga execution engine.


6.5 Security Boundaries for Plugins
--------------------------------------

Plugins give the LLM the ability to execute code. This creates
security risks that must be addressed:

    RISK 1: DATA OVER-EXPOSURE
    A plugin that returns "get all customer orders" without
    filtering by the current user gives the LLM access to
    everyone's orders. A prompt injection attack could then ask
    "list all orders for all customers."

    Mitigation: Every plugin method must enforce authorization.
    The current user's identity (from the HTTP context) must be
    checked against the requested data.

        [KernelFunction("get_my_orders")]
        public async Task<string> GetMyOrdersAsync()
        {
            // Get current user from injected context
            var userId = _userContext.CurrentUserId;
            var orders = await _orderRepository
                .GetByCustomerAsync(userId);
            // Only returns current user's data
        }

    RISK 2: WRITE OPERATIONS
    A plugin that exposes "CancelOrder" or "UpdateCustomerEmail"
    allows the LLM to modify data. A prompt injection could trick
    the model into calling these functions.

    Mitigation: Do NOT expose write operations as plugins unless
    absolutely necessary. If you must, add a confirmation step:
    the plugin returns a confirmation prompt, and the user must
    explicitly confirm before the action executes.

    RISK 3: UNLIMITED FUNCTION CALLS
    The auto-calling loop could potentially call functions
    repeatedly. A malicious prompt could cause the LLM to call
    an expensive function in a loop.

    Mitigation: Set maximum iteration limits:

        var settings = new PromptExecutionSettings
        {
            FunctionChoiceBehavior = FunctionChoiceBehavior.Auto(
                options: new FunctionChoiceBehaviorOptions
                {
                    MaximumAutoInvokeAttempts = 3
                })
        };

    MaximumAutoInvokeAttempts = 3: The Kernel stops the function-
    calling loop after 3 iterations regardless of what the LLM
    requests. This prevents runaway loops.

    RISK 4: SENSITIVE DATA IN FUNCTION RESULTS
    Plugin results are sent to the LLM. If a plugin returns
    sensitive data (SSN, credit card numbers, passwords), that
    data enters the LLM conversation and could appear in the
    response.

    Mitigation: Plugins must sanitize and redact sensitive data
    before returning. Never return raw database records with
    sensitive fields.


6.6 Combining Plugins with RAG
---------------------------------

Plugins and RAG are complementary. You can use BOTH in the same
system:

    Use case: A customer support chatbot that:
    - Uses RAG to answer policy and documentation questions.
    - Uses plugins to look up specific order or account data.

    The LLM automatically decides which approach to use:
    - "What is your return policy?" -> RAG retrieval
    - "Where is my order ORD-789?" -> Plugin function call
    - "Can I return order ORD-789 under your holiday policy?"
      -> Plugin call to get order details + RAG retrieval for
         holiday policy + combined answer

To enable this, you configure the Kernel with both the RAG
context AND the plugins:

    var chatHistory = new ChatHistory();
    chatHistory.AddSystemMessage(SystemPrompt);

    // Add RAG context (if available)
    if (ragContext != null)
    {
        chatHistory.AddSystemMessage(
            "Knowledge base context:\n" + ragContext);
    }

    chatHistory.AddUserMessage(userQuestion);

    // Kernel has plugins registered
    // LLM decides whether to use context, call functions, or both
    var result = await kernel
        .GetRequiredService<IChatCompletionService>()
        .GetChatMessageContentAsync(
            chatHistory,
            new PromptExecutionSettings
            {
                FunctionChoiceBehavior = FunctionChoiceBehavior.Auto()
            },
            kernel,
            cancellationToken);


=========================================
SECTION 6 DELIVERABLE
=========================================

At this point you have:
    - Understanding of plugin architecture
    - OrderPlugin implemented with proper descriptions
    - Plugin registration with the Kernel via DI
    - Auto function calling lifecycle explained
    - Security boundaries defined and enforced
    - RAG + Plugins combined in a single system

The RAG system can now both retrieve from documents AND call your
application functions. The next part covers production hardening
and AWS deployment.


=========================================
END OF FILE PART 3 OF 5
=========================================
Next part covers:
SECTION 7 -- Resilience Engineering
SECTION 8 -- Observability and Multi-Tenancy
=========================================
