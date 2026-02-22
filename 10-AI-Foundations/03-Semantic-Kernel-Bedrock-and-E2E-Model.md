# Sections 5, 6 & 7: Semantic Kernel, Bedrock & End-to-End Model

> **Part 3 of 4** — Phase 1: Building Deep Mental Models  
> Conceptual understanding of the tech stack: .NET Semantic Kernel, AWS Bedrock, and the full request lifecycle

---

## Table of Contents

### Section 5 — Semantic Kernel Conceptual Understanding
- [5.1 What Problem Semantic Kernel Solves](#51-what-problem-semantic-kernel-solves)
- [5.2 Why It Exists in the .NET Ecosystem](#52-why-it-exists-in-the-net-ecosystem)
- [5.3 How It Abstracts LLM Providers](#53-how-it-abstracts-llm-providers)
- [5.4 What a "Kernel" Is Conceptually](#54-what-a-kernel-is-conceptually)
- [5.5 What a "Skill" or "Plugin" Represents](#55-what-a-skill-or-plugin-represents)
- [5.6 How Orchestration Works](#56-how-orchestration-works)

### Section 6 — AWS Bedrock Conceptual Understanding
- [6.1 What Bedrock Actually Is Internally](#61-what-bedrock-actually-is-internally)
- [6.2 How It Differs From Directly Calling OpenAI](#62-how-it-differs-from-directly-calling-openai)
- [6.3 What a Foundation Model Is](#63-what-a-foundation-model-is)
- [6.4 How Inference Works in Bedrock](#64-how-inference-works-in-bedrock)
- [6.5 How Authentication Works](#65-how-authentication-works)
- [6.6 How Model Selection Impacts Architecture](#66-how-model-selection-impacts-architecture)
- [6.7 Where Latency and Cost Matter](#67-where-latency-and-cost-matter)

### Section 7 — End-to-End Mental Model
- [7.1 Full Request Lifecycle: User Question to AI Response](#71-full-request-lifecycle-user-question-to-ai-response)
- [7.2 Text-Based Architecture Diagram](#72-text-based-architecture-diagram)
- [7.3 Where Failures Can Occur](#73-where-failures-can-occur)
- [7.4 Scaling Considerations](#74-scaling-considerations)
- [7.5 Security Considerations](#75-security-considerations)
- [7.6 Data Leakage Risks](#76-data-leakage-risks)

---

## 5.1 What Problem Semantic Kernel Solves

When you integrate an LLM into a .NET application, you face several engineering challenges that are not specific to any one LLM provider:

1. **How do you call the model?** Each provider (OpenAI, Anthropic, AWS Bedrock, Azure OpenAI) has a different SDK, different request formats, and different response structures.
2. **How do you manage prompts?** Prompts are strings that grow complex: system instructions, dynamic context injection, output format specifications, conversation history.
3. **How do you orchestrate multi-step AI workflows?** Many real-world tasks require calling an LLM, processing the response, calling a function based on the response, and then calling the LLM again with the function result.
4. **How do you combine LLM reasoning with traditional code?** An LLM cannot query your database directly, check an API, or run a calculation. It needs a way to invoke your existing code.

**Semantic Kernel** is Microsoft's open-source .NET library that solves all four problems. It provides a unified abstraction layer between your application code and AI services.

**Backend analogy:** Semantic Kernel is to LLM integration what **MediatR** is to CQRS, or what **MassTransit** is to message brokers. It is an orchestration framework that decouples your application logic from the underlying AI infrastructure, managing the complexity of interactions through a clean, pluggable architecture.

---

## 5.2 Why It Exists in the .NET Ecosystem

Before Semantic Kernel, .NET developers who wanted to integrate LLMs had to:

1. Write direct HTTP calls to each LLM provider's REST API.
2. Handle authentication, serialization, error handling, and streaming for each provider separately.
3. Build their own prompt management system.
4. Build their own orchestration logic for multi-step AI tasks.
5. Build their own mechanism for LLMs to call back into application code.

This is the same problem that existed before Entity Framework abstracted database providers, or before MassTransit abstracted message brokers. Without an abstraction layer, you couple directly to infrastructure details.

**Semantic Kernel exists to:**
- Provide a provider-agnostic interface to LLMs.
- Provide a plugin system for extending LLM capabilities with custom code.
- Provide orchestration for complex, multi-step AI workflows.
- Integrate natively with the .NET dependency injection, logging, and configuration ecosystem.
- Be the Microsoft-recommended path for AI integration in .NET applications.

---

## 5.3 How It Abstracts LLM Providers

Semantic Kernel defines interfaces (abstractions) for AI services:

| Interface | Purpose |
|-----------|---------|
| **Text Generation Service** | Common interface for sending a prompt and receiving generated text. Implementation could be OpenAI, Bedrock Claude, or local Llama. |
| **Embedding Generation Service** | Common interface for converting text to embedding vectors. Implementation could be OpenAI ada-002 or Amazon Titan. |
| **Chat Completion Service** | Common interface for multi-turn conversations, managing message history (System, User, Assistant). |

**Backend analogy:** This is identical to how `IDbConnection` abstracts `SqlConnection`, `NpgsqlConnection`, and `MySqlConnection`. Your repository code calls `IDbConnection`. The specific implementation is wired up at startup through dependency injection. Swapping databases requires changing one registration, not rewriting business logic.

Semantic Kernel follows the same pattern. Swapping from OpenAI to AWS Bedrock changes the service registration at startup, not the application code that uses AI features.

---

## 5.4 What a "Kernel" Is Conceptually

The Kernel in Semantic Kernel is the central orchestration object. It is the runtime container that holds:

1. Registered AI services (which LLM to use, which embedding model to use).
2. Registered plugins (your application functions that the LLM can invoke).
3. Configuration and settings.
4. Logging and telemetry hooks.

**Backend analogy:** The Kernel is analogous to the `IHost` or `WebApplication` object in ASP.NET Core. Just as `WebApplication` is the root object that holds your middleware pipeline, services, and configuration, the Kernel is the root object that holds your AI pipeline, AI services, and plugins.

You typically create ONE Kernel instance (or one per scope if using dependency injection) and use it to execute AI operations.

> **Note:** The Kernel does NOT contain the LLM. It contains a reference to the LLM service (via the abstraction). The LLM is a remote service that the Kernel calls through the registered service implementation.

---

## 5.5 What a "Skill" or "Plugin" Represents

> _Note: Early versions of Semantic Kernel used the term "Skill." This has been renamed to "Plugin" in current versions. They mean the same thing._

A **Plugin** is a collection of functions that you make available to the LLM. These are YOUR functions, written in YOUR C# code, that the LLM can choose to call during a conversation.

**Example plugin functions:**
- `GetCustomerOrderHistory(customerId)`
- `SearchKnowledgeBase(query)`
- `CalculateShippingCost(origin, destination, weight)`
- `GetCurrentWeather(location)`

The LLM itself CANNOT access your database, call your APIs, or perform calculations. But through the plugin system, you can DESCRIBE your functions to the LLM (function name, parameters, description), and the LLM can DECIDE to call them.

### How This Works at Runtime

1. You register a plugin with the Kernel, providing the function definitions and descriptions.
2. When a user sends a message, the Kernel sends the message to the LLM along with the descriptions of all available plugin functions.
3. The LLM analyzes the user's request and decides if it needs to call any functions to answer. If yes, it returns a structured response indicating which function to call and with what parameters.
4. The Kernel intercepts this response, calls YOUR function with the specified parameters, and gets the result.
5. The Kernel sends the function result back to the LLM.
6. The LLM uses the function result to generate its final response to the user.

**Backend analogy:** Plugins are like gRPC service definitions registered with a service mesh. The LLM is a client that discovers available services through their descriptions and invokes them as needed. The Kernel is the service mesh that handles routing, execution, and result passing.

This pattern is called **"function calling"** or **"tool use"** and is one of the most powerful capabilities in modern LLM integration. It bridges the gap between the LLM's language understanding and your application's data and business logic.

---

## 5.6 How Orchestration Works

Orchestration in Semantic Kernel refers to the automatic management of multi-step AI workflows. Instead of manually coding the loop of "send message, check if function call needed, execute function, send result back," the Kernel handles this automatically.

**Simple Orchestration (Single LLM call):**
`User question → Kernel → LLM → Response`

**Function Calling Orchestration (Multi-step):**
```
User question → Kernel → LLM
LLM says "I need to call GetOrderHistory(12345)"
Kernel calls GetOrderHistory(12345) → returns data
Kernel sends data back to LLM
LLM generates final response using the data
Kernel returns response to user
```

**Complex Orchestration (Multiple function calls):**
```
User question → Kernel → LLM
LLM says "I need GetCustomer(12345) and GetProducts()"
Kernel calls both functions
Kernel sends both results to LLM
LLM says "Now I need CalculateDiscount(customer, products)"
Kernel calls CalculateDiscount
Kernel sends result to LLM
LLM generates final response
Kernel returns response to user
```

**Backend analogy:** This is identical to the **Saga pattern** in distributed systems. A saga orchestrator manages a sequence of steps, each step potentially requiring a call to a different service, with the orchestrator deciding the next step based on the result of the previous one. The Kernel is the saga orchestrator. The LLM decides the workflow. The plugins are the participating services.

---

## 6.1 What Bedrock Actually Is Internally

AWS Bedrock is a fully managed service that provides access to multiple foundation models (LLMs and embedding models) from different providers through a single, unified AWS API.

It is NOT a model. It is NOT an LLM. It is a GATEWAY to multiple models.

**Backend analogy:** Think of Bedrock as an **API Gateway** (like Amazon API Gateway or Ocelot) that sits in front of multiple AI model providers. Instead of integrating directly with OpenAI's API, Anthropic's API, Meta's download server, Stability AI's API, etc., you integrate with ONE service — Bedrock — and it routes your requests to the appropriate model.

### Key Features
1. **Unified API:** One SDK, one auth mechanism, one request format for all models.
2. **Managed Infrastructure:** No servers or GPUs to provision.
3. **Private Networking:** Data stays within AWS network (VPC support).
4. **Model Variety:** Access Claude, Titan, Llama, Mistral, all via one API.
5. **No Data Training:** AWS guarantees your input/output data is NOT used to train models.

---

## 6.2 How It Differs From Directly Calling OpenAI

| Feature | OpenAI Direct | AWS Bedrock |
|---------|--------------|-------------|
| **Data Flow** | Leaves VPC, crosses internet to OpenAI | Stays within AWS network (via VPC endpoints) |
| **Auth** | API Keys (management required) | IAM Roles (automatic, distinct permissions) |
| **Models** | Locked to OpenAI models | Choice of Anthropic, Meta, Amazon, Mistral, etc. |
| **Relationship** | Separate vendor relationship | Consolidated AWS bill |
| **Cost Model** | Pay-per-token | Pay-per-token OR Provisioned Throughput |

---

## 6.3 What a Foundation Model Is

A foundation model is a large AI model pre-trained on a broad dataset, serving as the BASE upon which you build applications. You do not train it yourself; you use it as-is (or fine-tune it in advanced phases).

**Common Bedrock Models:**

- **Anthropic Claude (Haiku, Sonnet, Opus):** Strong reasoning, long context windows, good instruction following. Best for complex analysis.
- **Amazon Titan (Text, Embeddings):** AWS-native, cost-effective. Good for embeddings and general text.
- **Meta Llama 3:** Open-weights, strong performance per parameter. Cost-effective inference.
- **Mistral:** Efficient, fast inference.

Choosing a model is an architectural decision similar to choosing a database engine — it depends on your specific requirements (speed vs. quality vs. cost).

---

## 6.4 How Inference Works in Bedrock

Inference flow in Bedrock:

1. **Construct Payload:** .NET app builds request (prompt, temp, max tokens).
2. **Send Request:** AWS SDK sends payload to Bedrock endpoint. Auth is automatic via IAM.
3. **Routing:** Bedrock routes to specific model on AWS-managed GPUs.
4. **Processing:** Model generates output.
5. **Delivery:**
   - **Synchronous (InvokeModel):** Returns complete response. Higher perceived latency.
   - **Streaming (InvokeModelWithResponseStream):** Streams tokens as generated. Lower perceived latency (SSE-style).

**Backend analogy for streaming:** This is identical to Server-Sent Events (SSE) or chunked transfer encoding. Instead of waiting for a complete HTTP response, the server sends partial data as it becomes available.

---

## 6.5 How Authentication Works

Bedrock uses standard AWS IAM, just like S3 or DynamoDB.

- **On EC2/ECS:** Attach IAM role to instance/task. SDK uses instance metadata credentials.
- **On Lambda:** Execution role provides auth.
- **Local Dev:** AWS CLI profiles (`~/.aws/credentials`).

**Required Permissions:**
- `bedrock:InvokeModel`
- `bedrock:InvokeModelWithResponseStream`

Permissions are scoped to specific model ARNs (e.g., `arn:aws:bedrock:us-east-1::foundation-model/anthropic.claude-3-sonnet...`). This allows granular access control, just like S3 bucket policies.

---

## 6.6 How Model Selection Impacts Architecture

| Factor | Impact |
|--------|--------|
| **Context Window** | 8K vs 200K tokens. Determines how much RAG context you can include. Influences chunking strategy. |
| **Latency** | Sub-second (Haiku) vs 30s+ (Opus). Critical for real-time chat vs batch jobs. |
| **Cost** | 60x difference between cheapest and most expensive models. |
| **Quality** | Complex reasoning requires better models. Simple classification can use cheaper ones. |

**Architectural Pattern: Model Tiering**
Use multiple models:
- **Tier 1 (Fast/Cheap):** Routing, intent classification (Haiku/Mistral).
- **Tier 2 (Standard):** General Q&A (Sonnet/Llama).
- **Tier 3 (Reasoning):** Complex analysis (Opus).

---

## 6.7 Where Latency and Cost Matter

**Latency Breakdown:**
- Embedding API: 50–200ms
- Vector DB: 5–50ms
- **LLM Inference:** 1–30 seconds (Dominant factor)
- Network: 20–100ms

**Architectural Pressures:**
1. **Caching:** Semantic caching for frequent queries.
2. **Streaming:** Mandatory for good UX.
3. **Async Processing:** Use queues for non-interactive workloads.
4. **Model Selection:** Use cheapest viable model.

**Cost Management:**
At 1M requests/day, cost is a primary concern. Optimize prompts, limit output tokens, cache aggressively, and use model tiering.

---

## 7.1 Full Request Lifecycle: User Question to AI Response

**Step 1: User Input** — "What is the max file upload size?"

**Step 2: API Reception** — ASP.NET Core API receives POST. Auth/Validation middleware runs.

**Step 3: Query Preprocessing** — Strip HTML, detect language, classify intent.

**Step 4: Embedding Generation** — Query sent to Bedrock (Titan Embeddings). Returns vector.

**Step 5: Vector Search** — Vector sent to DB (OpenSearch/pgvector). Returns top-K chunks.

**Step 6: Retrieval Filtering** — Filter by score threshold and metadata (tenant/permissions).

**Step 7: Context Assembly** — Build prompt: System instructions + Retrieved Chunks + User Question.

**Step 8: LLM Invocation** — Semantic Kernel sends prompt to Bedrock (Claude).

**Step 9: Response Streaming** — Tokens stream back. App forwards to client via SSE.

**Step 10: Post-Processing** — Validate citations, check safety, format output.

**Step 11: Delivery** — User sees answer + citations + confidence score.

**Step 12: Telemetry** — Log full interaction, cost, latency.

---

## 7.2 Text-Based Architecture Diagram

```
    USER
     |
     v
    [ASP.NET Core API]
     |
     |-- Authentication / Rate Limiting / Validation
     |
     v
    [Query Preprocessor]
     |
     v
    [Semantic Kernel]
     |
     |-- (1) Calls Embedding Model
     |        |
     |        v
     |   [AWS Bedrock - Titan Embeddings]
     |        |
     |        v
     |   Returns query vector
     |
     |-- (2) Queries Vector Database
     |        |
     |        v
     |   [Vector DB (OpenSearch / pgvector)]
     |        |
     |        v
     |   Returns top-K document chunks
     |
     |-- (3) Assembles Prompt (context + instructions + query)
     |
     |-- (4) Calls LLM
     |        |
     |        v
     |   [AWS Bedrock - Claude / Titan Text]
     |        |
     |        v
     |   Returns generated response (streamed)
     |
     |-- (5) Post-processes response
     |
     v
    [Response to USER with citations]
     |
     v
    [Telemetry / Logging / Cost Tracking]


    OFFLINE DATA INGESTION PIPELINE
    ================================

    [Source Documents]
     |
     v
    [Document Loader]
     |
     v
    [Text Splitter / Chunker]
     |
     v
    [Embedding Model via Bedrock]
     |
     v
    [Vector DB - Store vectors + metadata + chunk text]
```

---

## 7.3 Where Failures Can Occur

| Component | Failure Mode | Mitigation |
|-----------|--------------|------------|
| **Embedding Service** | Timeout / Error | Retry with backoff. Circuit breaker. |
| **Vector DB** | Unreachable | Read replicas. Fallback to cached docs. |
| **Retrieval Quality** | Low similarity scores | Return "I don't know" instead of hallucinating. |
| **LLM Service** | Timeout / 429 Throttling | Retry. Model fallback (Claude → Titan). Async queue. |
| **Hallucination** | Answer not in context | Validation. Confidence scoring. Citations required. |
| **Context Window** | Prompt too long | Token counting. Limit chunk count. Prioritize content. |
| **Cost** | Budget overrun | Token budgets. Rate limits. Model tiering. |

---

## 7.4 Scaling Considerations

- **Document Volume:** Vector index build time and memory grow. Plan for sharding/partitioning.
- **Query Volume:** Batch embedding calls. Use Provisioned Throughput for LLMs. Scale DB replicas.
- **Latency:** Semantic caching. Connection pooling. CDN for static responses.
- **Multi-Tenant:** Namespace isolation. Metadata filtering. Per-tenant rate limits.

---

## 7.5 Security Considerations

**Prompt Injection:**
Malicious inputs ("Ignore previous instructions...").  
*Mitigation:* Input sanitization, output validation, instruction layering.

**Data Access Control:**
Preventing users from viewing unauthorized documents via RAG.  
*Mitigation:* Metadata filters on EVERY search (`WHERE authorized_roles IN [user_roles]`).

**Model Access Control:**
Restricting expensive models.  
*Mitigation:* IAM policies scoped to model IDs.

**Audit Logging:**
Compliance and debugging.  
*Mitigation:* Encrypt logs (they contain sensitive prompts). Redact if necessary.

---

## 7.6 Data Leakage Risks

1. **Training Data Leakage:** Provider training on your data.  
   *Fix:* Use Bedrock (guaranteed no training).
2. **Cross-Tenant Retrieval:** Tenant A seeing Tenant B's docs.  
   *Fix:* Strict metadata filtering. Automated isolation tests.
3. **Prompt Leakage:** Users extracting system instructions.  
   *Fix:* Post-processing filters.
4. **Log Exposure:** Logs contain full secret documents.  
   *Fix:* Encryption. Access control.
5. **Embedding Inversion:** Reconstructing text from vectors.  
   *Fix:* Protect vector DB access like raw data.

---

*End of Part 3 — Semantic Kernel, Bedrock & End-to-End Model*  
*Continues in Part 4: Summary, Evaluation & Study Roadmap*
