# Module 5 — Full Manual RAG Loop (No Frameworks)

> *"Before you use any framework, you must build the thing the framework automates. Otherwise, when the framework breaks (and it will), you won't know what broke."*

---

## What We're Building

In this module, you build a complete RAG pipeline as a console application. No Semantic Kernel. No LangChain. No abstraction layers. Every step is explicit, visible, and under your control.

The flow:

```
1. Load document from file system
2. Chunk the document
3. Embed each chunk
4. Store chunks with embeddings in PostgreSQL (pgvector)
5. Accept user question from console
6. Embed the question
7. Retrieve top K similar chunks from the database
8. Construct a prompt with retrieved context
9. Send prompt to LLM
10. Parse and display the response
```

This is the exact flow that every RAG framework automates. Understanding it at this level means you can debug any framework, optimize any bottleneck, and build custom behavior that frameworks don't support.

---

## Prerequisites

```bash
# Create the project
dotnet new console -n RagHandbook.ManualRag
cd RagHandbook.ManualRag

# Add packages
dotnet add package Npgsql
dotnet add package Pgvector
dotnet add package Pgvector.Npgsql
dotnet add package System.Net.Http.Json
```

PostgreSQL with pgvector running (use the Docker setup from Module 4):

```bash
docker compose up -d
```

Environment variables:

```bash
export OPENAI_API_KEY=your_key_here
export POSTGRES_CONNECTION="Host=localhost;Port=5432;Database=raghandbook;Username=rag;Password=rag_password"
```

---

## Step 1: Load Document

```csharp
namespace RagHandbook.ManualRag;

/// <summary>
/// Step 1: Load a document from the file system.
/// 
/// In a production system, this would be a document ingestion service
/// that handles multiple file formats (PDF, DOCX, HTML, etc.)
/// For this handbook, we work with plain text and Markdown.
/// </summary>
public static class DocumentLoader
{
    public static async Task<(string Content, string FileName)> LoadAsync(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"Document not found: {filePath}");

        Console.WriteLine($"[LOAD] Reading document: {filePath}");
        
        string content = await File.ReadAllTextAsync(filePath);
        string fileName = Path.GetFileName(filePath);
        
        Console.WriteLine($"[LOAD] Document loaded: {content.Length} characters");
        
        return (content, fileName);
    }
}
```

## Step 2: Chunk the Document

```csharp
namespace RagHandbook.ManualRag;

/// <summary>
/// Step 2: Split the document into semantically coherent chunks.
/// 
/// Using section-based chunking with paragraph sub-chunking.
/// This strategy works well for structured documents (Markdown, docs with headers).
/// For unstructured text, switch to SentenceChunkingStrategy.
/// </summary>
public static class DocumentChunker
{
    /// <summary>
    /// Chunks a document into pieces suitable for embedding.
    /// Each chunk is self-contained and covers one topic.
    /// </summary>
    public static List<ChunkData> ChunkDocument(
        string content, string documentId, string fileName, int maxChunkSize = 800)
    {
        Console.WriteLine($"[CHUNK] Chunking document with max chunk size: {maxChunkSize} chars");

        var chunks = new List<ChunkData>();
        
        // Split by markdown headers or double newlines
        var sections = SplitIntoSections(content);
        int chunkIndex = 0;

        foreach (var (heading, body) in sections)
        {
            if (string.IsNullOrWhiteSpace(body))
                continue;

            // If section fits in one chunk, use it as-is
            if (body.Length <= maxChunkSize)
            {
                chunks.Add(new ChunkData
                {
                    ChunkIndex = chunkIndex++,
                    Content = body.Trim(),
                    SectionHeading = heading,
                    DocumentId = documentId,
                    FileName = fileName
                });
            }
            else
            {
                // Sub-chunk large sections by paragraphs
                var paragraphs = body.Split(
                    ["\n\n", "\r\n\r\n"],
                    StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

                var buffer = new List<string>();
                int bufferLength = 0;

                foreach (var para in paragraphs)
                {
                    if (bufferLength + para.Length > maxChunkSize && buffer.Count > 0)
                    {
                        chunks.Add(new ChunkData
                        {
                            ChunkIndex = chunkIndex++,
                            Content = string.Join("\n\n", buffer),
                            SectionHeading = heading,
                            DocumentId = documentId,
                            FileName = fileName
                        });
                        buffer.Clear();
                        bufferLength = 0;
                    }

                    buffer.Add(para);
                    bufferLength += para.Length + 2;
                }

                if (buffer.Count > 0)
                {
                    chunks.Add(new ChunkData
                    {
                        ChunkIndex = chunkIndex++,
                        Content = string.Join("\n\n", buffer),
                        SectionHeading = heading,
                        DocumentId = documentId,
                        FileName = fileName
                    });
                }
            }
        }

        Console.WriteLine($"[CHUNK] Produced {chunks.Count} chunks");
        Console.WriteLine($"[CHUNK] Avg size: {chunks.Average(c => c.Content.Length):F0} chars");
        
        return chunks;
    }

    private static List<(string? Heading, string Body)> SplitIntoSections(string content)
    {
        var sections = new List<(string? Heading, string Body)>();
        var lines = content.Split('\n');
        
        string? currentHeading = null;
        var currentBody = new List<string>();

        foreach (var line in lines)
        {
            if (line.TrimStart().StartsWith('#'))
            {
                // Save previous section
                if (currentBody.Count > 0)
                {
                    sections.Add((currentHeading, string.Join('\n', currentBody)));
                    currentBody.Clear();
                }
                
                currentHeading = line.TrimStart('#', ' ');
            }
            else
            {
                currentBody.Add(line);
            }
        }

        // Don't forget the last section
        if (currentBody.Count > 0)
            sections.Add((currentHeading, string.Join('\n', currentBody)));

        return sections;
    }
}

public sealed class ChunkData
{
    public int ChunkIndex { get; init; }
    public required string Content { get; init; }
    public string? SectionHeading { get; init; }
    public required string DocumentId { get; init; }
    public required string FileName { get; init; }
    
    // Filled after embedding
    public float[]? Embedding { get; set; }
}
```

## Step 3: Embed Each Chunk

```csharp
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace RagHandbook.ManualRag;

/// <summary>
/// Step 3: Convert each chunk's text into a vector embedding.
/// 
/// This is where text becomes searchable by meaning.
/// Each chunk's text is sent to the embedding API, and the returned
/// vector is attached to the chunk for storage.
/// </summary>
public sealed class EmbeddingClient : IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly string _model;
    private int _totalTokensUsed;

    public EmbeddingClient(string apiKey, string model = "text-embedding-3-small")
    {
        _model = model;
        _httpClient = new HttpClient();
        _httpClient.DefaultRequestHeaders.Add("Authorization", $"Bearer {apiKey}");
    }

    /// <summary>
    /// Embeds a single text and returns the vector.
    /// Used for the user's query (single embedding in real-time).
    /// </summary>
    public async Task<float[]> EmbedSingleAsync(string text, CancellationToken ct = default)
    {
        var request = new { input = text, model = _model };
        var response = await _httpClient.PostAsJsonAsync(
            "https://api.openai.com/v1/embeddings", request, ct);
        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<EmbeddingApiResponse>(ct);
        _totalTokensUsed += result!.Usage.TotalTokens;
        
        return result.Data[0].Embedding;
    }

    /// <summary>
    /// Embeds multiple texts in a single API call (batch).
    /// Used during document ingestion to embed all chunks efficiently.
    /// 
    /// OpenAI supports up to 2048 texts per batch request.
    /// </summary>
    public async Task<float[][]> EmbedBatchAsync(
        IReadOnlyList<string> texts, CancellationToken ct = default)
    {
        // OpenAI allows batches, but has token limits per request.
        // For simplicity, we process in batches of 100 texts.
        const int batchSize = 100;
        var allEmbeddings = new List<float[]>();

        for (int i = 0; i < texts.Count; i += batchSize)
        {
            var batch = texts.Skip(i).Take(batchSize).ToArray();
            
            Console.WriteLine($"[EMBED] Embedding batch {i / batchSize + 1}" +
                            $" ({batch.Length} texts)...");

            var request = new { input = batch, model = _model };
            var response = await _httpClient.PostAsJsonAsync(
                "https://api.openai.com/v1/embeddings", request, ct);
            response.EnsureSuccessStatusCode();

            var result = await response.Content.ReadFromJsonAsync<EmbeddingApiResponse>(ct);
            _totalTokensUsed += result!.Usage.TotalTokens;

            var ordered = result.Data.OrderBy(d => d.Index).Select(d => d.Embedding);
            allEmbeddings.AddRange(ordered);
        }

        Console.WriteLine($"[EMBED] Total tokens used: {_totalTokensUsed}");
        return allEmbeddings.ToArray();
    }

    public void Dispose() => _httpClient.Dispose();
}

// DTOs for the OpenAI API response
file sealed class EmbeddingApiResponse
{
    [JsonPropertyName("data")]
    public required EmbeddingItem[] Data { get; init; }
    
    [JsonPropertyName("usage")]
    public required UsageInfo Usage { get; init; }
}

file sealed class EmbeddingItem
{
    [JsonPropertyName("embedding")]
    public required float[] Embedding { get; init; }
    
    [JsonPropertyName("index")]
    public int Index { get; init; }
}

file sealed class UsageInfo
{
    [JsonPropertyName("total_tokens")]
    public int TotalTokens { get; init; }
}
```

## Step 4: Store in PostgreSQL

```csharp
using Npgsql;
using Pgvector;
using Pgvector.Npgsql;

namespace RagHandbook.ManualRag;

/// <summary>
/// Step 4: Store chunks and their embeddings in PostgreSQL with pgvector.
/// 
/// Also handles Step 7: Retrieving similar chunks for a query.
/// </summary>
public sealed class VectorStore
{
    private readonly string _connectionString;

    public VectorStore(string connectionString)
    {
        _connectionString = connectionString;
    }

    /// <summary>
    /// Creates a connection with pgvector support registered.
    /// </summary>
    private async Task<NpgsqlConnection> ConnectAsync(CancellationToken ct = default)
    {
        var dataSourceBuilder = new NpgsqlDataSourceBuilder(_connectionString);
        dataSourceBuilder.UseVector();
        var dataSource = dataSourceBuilder.Build();
        
        var conn = dataSource.CreateConnection();
        await conn.OpenAsync(ct);
        return conn;
    }

    /// <summary>
    /// Ensures the chunks table and indexes exist.
    /// Run this once during application startup.
    /// </summary>
    public async Task InitializeSchemaAsync(CancellationToken ct = default)
    {
        await using var conn = await ConnectAsync(ct);

        const string sql = """
            CREATE EXTENSION IF NOT EXISTS vector;
            
            CREATE TABLE IF NOT EXISTS chunks (
                id              UUID PRIMARY KEY DEFAULT gen_random_uuid(),
                embedding       vector(1536) NOT NULL,
                content         TEXT NOT NULL,
                document_id     TEXT NOT NULL,
                document_name   TEXT NOT NULL,
                chunk_index     INT NOT NULL,
                section_heading TEXT,
                embedding_model TEXT NOT NULL DEFAULT 'text-embedding-3-small',
                created_at      TIMESTAMPTZ NOT NULL DEFAULT now()
            );
            
            -- Create HNSW index if it doesn't exist
            DO $$
            BEGIN
                IF NOT EXISTS (
                    SELECT 1 FROM pg_indexes 
                    WHERE indexname = 'idx_chunks_embedding_hnsw'
                ) THEN
                    CREATE INDEX idx_chunks_embedding_hnsw ON chunks 
                        USING hnsw (embedding vector_cosine_ops)
                        WITH (m = 16, ef_construction = 200);
                END IF;
            END $$;
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync(ct);
        
        Console.WriteLine("[STORE] Schema initialized");
    }

    /// <summary>
    /// Stores an array of chunks with their embeddings.
    /// Uses a transaction for atomicity.
    /// </summary>
    public async Task StoreChunksAsync(
        IReadOnlyList<ChunkData> chunks, CancellationToken ct = default)
    {
        await using var conn = await ConnectAsync(ct);
        await using var tx = await conn.BeginTransactionAsync(ct);

        try
        {
            foreach (var chunk in chunks)
            {
                if (chunk.Embedding is null)
                    throw new InvalidOperationException(
                        $"Chunk {chunk.ChunkIndex} has no embedding. Embed before storing.");

                const string sql = """
                    INSERT INTO chunks (
                        embedding, content, document_id, document_name,
                        chunk_index, section_heading
                    ) VALUES (
                        @embedding, @content, @documentId, @documentName,
                        @chunkIndex, @sectionHeading
                    )
                    """;

                await using var cmd = new NpgsqlCommand(sql, conn, tx);
                cmd.Parameters.AddWithValue("embedding", new Vector(chunk.Embedding));
                cmd.Parameters.AddWithValue("content", chunk.Content);
                cmd.Parameters.AddWithValue("documentId", chunk.DocumentId);
                cmd.Parameters.AddWithValue("documentName", chunk.FileName);
                cmd.Parameters.AddWithValue("chunkIndex", chunk.ChunkIndex);
                cmd.Parameters.AddWithValue("sectionHeading",
                    (object?)chunk.SectionHeading ?? DBNull.Value);

                await cmd.ExecuteNonQueryAsync(ct);
            }

            await tx.CommitAsync(ct);
            Console.WriteLine($"[STORE] Stored {chunks.Count} chunks in PostgreSQL");
        }
        catch
        {
            await tx.RollbackAsync(ct);
            throw;
        }
    }

    /// <summary>
    /// Step 7: Retrieve the top K chunks most similar to the query embedding.
    /// This is the RETRIEVAL step — the R in RAG.
    /// </summary>
    public async Task<List<SearchResult>> RetrieveAsync(
        float[] queryEmbedding, int topK = 5, CancellationToken ct = default)
    {
        await using var conn = await ConnectAsync(ct);

        const string sql = """
            SELECT 
                content,
                document_name,
                section_heading,
                chunk_index,
                1 - (embedding <=> @queryEmbedding) AS similarity
            FROM chunks
            ORDER BY embedding <=> @queryEmbedding
            LIMIT @topK
            """;

        await using var cmd = new NpgsqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("queryEmbedding", new Vector(queryEmbedding));
        cmd.Parameters.AddWithValue("topK", topK);

        var results = new List<SearchResult>();

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            results.Add(new SearchResult
            {
                Content = reader.GetString(0),
                DocumentName = reader.GetString(1),
                SectionHeading = reader.IsDBNull(2) ? null : reader.GetString(2),
                ChunkIndex = reader.GetInt32(3),
                Similarity = reader.GetDouble(4)
            });
        }

        Console.WriteLine($"[RETRIEVE] Found {results.Count} relevant chunks");
        foreach (var r in results)
        {
            Console.WriteLine($"  [{r.Similarity:F4}] {r.DocumentName}" +
                            $"{(r.SectionHeading != null ? $" > {r.SectionHeading}" : "")}" +
                            $" (chunk {r.ChunkIndex})");
        }

        return results;
    }
}

public sealed class SearchResult
{
    public required string Content { get; init; }
    public required string DocumentName { get; init; }
    public string? SectionHeading { get; init; }
    public int ChunkIndex { get; init; }
    public double Similarity { get; init; }
}
```

## Steps 5-6: Question Input and Embedding

These are handled inline in the main program. The user types a question, and we embed it using the same `EmbeddingClient`.

## Step 8: Construct the Prompt

```csharp
namespace RagHandbook.ManualRag;

/// <summary>
/// Step 8: Construct a prompt that includes retrieved context and the user's question.
/// 
/// This is where you control exactly what the LLM sees. The prompt design
/// directly impacts answer quality, citation accuracy, and hallucination rate.
/// </summary>
public static class PromptBuilder
{
    /// <summary>
    /// Builds a grounded prompt that instructs the LLM to answer using ONLY
    /// the provided context and cite its sources.
    /// </summary>
    public static string BuildGroundedPrompt(
        string userQuestion,
        IReadOnlyList<SearchResult> retrievedChunks)
    {
        // Build the context section from retrieved chunks
        var contextParts = new List<string>();
        
        for (int i = 0; i < retrievedChunks.Count; i++)
        {
            var chunk = retrievedChunks[i];
            string source = chunk.SectionHeading is not null
                ? $"{chunk.DocumentName} > {chunk.SectionHeading}"
                : chunk.DocumentName;

            contextParts.Add($"""
                [Source {i + 1}: {source}]
                {chunk.Content}
                """);
        }

        string context = string.Join("\n\n---\n\n", contextParts);

        // Build the full prompt
        // This is a carefully structured prompt that:
        // 1. Gives the LLM a clear role
        // 2. Provides the retrieved context
        // 3. Sets strict rules about using only the context
        // 4. Asks the question
        // 5. Requests citation
        string prompt = $"""
            You are a helpful assistant that answers questions based ONLY on the provided context.

            RULES:
            - Answer the question using ONLY the information in the context below.
            - If the context does not contain enough information to answer the question, say "I don't have enough information in the provided documents to answer this question."
            - Do NOT use any knowledge outside of the provided context.
            - Cite which source(s) you used in your answer by referencing [Source N].
            - Be concise but complete.

            CONTEXT:
            {context}

            QUESTION:
            {userQuestion}

            ANSWER:
            """;

        Console.WriteLine($"[PROMPT] Built prompt with {retrievedChunks.Count} context chunks");
        Console.WriteLine($"[PROMPT] Total prompt length: {prompt.Length} characters");

        return prompt;
    }
}
```

## Step 9: Send to LLM

```csharp
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace RagHandbook.ManualRag;

/// <summary>
/// Step 9: Send the constructed prompt to the LLM and get a response.
/// 
/// This is the GENERATION step — the G in RAG.
/// The LLM reads the context we provided and writes an answer.
/// It does NOT search, retrieve, or verify anything.
/// </summary>
public sealed class LlmClient : IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly string _model;

    public LlmClient(string apiKey, string model = "gpt-4o-mini")
    {
        _model = model;
        _httpClient = new HttpClient();
        _httpClient.DefaultRequestHeaders.Add("Authorization", $"Bearer {apiKey}");
    }

    /// <summary>
    /// Sends a prompt to the LLM and returns the generated response.
    /// </summary>
    public async Task<LlmResponse> GenerateAsync(
        string prompt, CancellationToken ct = default)
    {
        Console.WriteLine("[LLM] Sending prompt to LLM...");

        var request = new
        {
            model = _model,
            messages = new[]
            {
                new { role = "user", content = prompt }
            },
            temperature = 0.1,  // Low temperature for factual retrieval tasks
            max_tokens = 1000
        };

        var response = await _httpClient.PostAsJsonAsync(
            "https://api.openai.com/v1/chat/completions", request, ct);
        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<ChatCompletionResponse>(ct);
        var choice = result!.Choices[0];

        Console.WriteLine($"[LLM] Response received ({choice.Message.Content.Length} chars)");
        Console.WriteLine($"[LLM] Tokens used: {result.Usage.TotalTokens}" +
                        $" (prompt: {result.Usage.PromptTokens}" +
                        $", completion: {result.Usage.CompletionTokens})");

        return new LlmResponse
        {
            Answer = choice.Message.Content,
            PromptTokens = result.Usage.PromptTokens,
            CompletionTokens = result.Usage.CompletionTokens,
            TotalTokens = result.Usage.TotalTokens
        };
    }

    public void Dispose() => _httpClient.Dispose();
}

public sealed class LlmResponse
{
    public required string Answer { get; init; }
    public int PromptTokens { get; init; }
    public int CompletionTokens { get; init; }
    public int TotalTokens { get; init; }
}

// DTOs for OpenAI Chat Completions API
file sealed class ChatCompletionResponse
{
    [JsonPropertyName("choices")]
    public required ChoiceItem[] Choices { get; init; }
    
    [JsonPropertyName("usage")]
    public required UsageInfo Usage { get; init; }
}

file sealed class ChoiceItem
{
    [JsonPropertyName("message")]
    public required MessageItem Message { get; init; }
}

file sealed class MessageItem
{
    [JsonPropertyName("content")]
    public required string Content { get; init; }
}

file sealed class UsageInfo
{
    [JsonPropertyName("prompt_tokens")]
    public int PromptTokens { get; init; }
    
    [JsonPropertyName("completion_tokens")]
    public int CompletionTokens { get; init; }
    
    [JsonPropertyName("total_tokens")]
    public int TotalTokens { get; init; }
}
```

## Steps 10-11: The Main Program — Putting It All Together

```csharp
using RagHandbook.ManualRag;

// ============================================================
// FULL MANUAL RAG LOOP
// No frameworks. No abstractions. Every step visible.
// ============================================================

Console.WriteLine("╔══════════════════════════════════════════╗");
Console.WriteLine("║    Manual RAG Pipeline — .NET Console    ║");
Console.WriteLine("╚══════════════════════════════════════════╝");
Console.WriteLine();

// --- Configuration ---
string apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY")
    ?? throw new InvalidOperationException("Set OPENAI_API_KEY environment variable");

string connectionString = Environment.GetEnvironmentVariable("POSTGRES_CONNECTION")
    ?? "Host=localhost;Port=5432;Database=raghandbook;Username=rag;Password=rag_password";

// --- Initialize services ---
using var embeddingClient = new EmbeddingClient(apiKey);
using var llmClient = new LlmClient(apiKey);
var vectorStore = new VectorStore(connectionString);

// --- Phase 1: INGESTION (offline, run once per document) ---
Console.WriteLine("═══ PHASE 1: INGESTION ═══\n");

// Step 1: Initialize database schema
await vectorStore.InitializeSchemaAsync();

// Step 2: Load document
string documentPath = args.Length > 0
    ? args[0]
    : "sample_document.md";

if (!File.Exists(documentPath))
{
    Console.WriteLine($"No document found at: {documentPath}");
    Console.WriteLine("Creating a sample document for demonstration...\n");
    await CreateSampleDocument(documentPath);
}

var (documentContent, fileName) = await DocumentLoader.LoadAsync(documentPath);

// Step 3: Chunk the document
string documentId = Guid.NewGuid().ToString();
var chunks = DocumentChunker.ChunkDocument(documentContent, documentId, fileName);

// Step 4: Embed all chunks
Console.WriteLine(); 
var texts = chunks.Select(c => c.Content).ToList();
var embeddings = await embeddingClient.EmbedBatchAsync(texts);

for (int i = 0; i < chunks.Count; i++)
{
    chunks[i].Embedding = embeddings[i];
}

// Step 5: Store in PostgreSQL
Console.WriteLine();
await vectorStore.StoreChunksAsync(chunks);

Console.WriteLine();
Console.WriteLine("✅ Ingestion complete. Document chunked, embedded, and stored.\n");

// --- Phase 2: QUERY (real-time, runs per user question) ---
Console.WriteLine("═══ PHASE 2: QUERY ═══\n");
Console.WriteLine("Ask questions about the document. Type 'exit' to quit.\n");

while (true)
{
    Console.Write("Your question: ");
    string? question = Console.ReadLine();

    if (string.IsNullOrWhiteSpace(question) || question.Equals("exit", StringComparison.OrdinalIgnoreCase))
        break;

    Console.WriteLine();

    // Step 6: Embed the question
    Console.WriteLine("[QUERY] Embedding your question...");
    float[] questionEmbedding = await embeddingClient.EmbedSingleAsync(question);

    // Step 7: Retrieve top K similar chunks
    Console.WriteLine();
    var results = await vectorStore.RetrieveAsync(questionEmbedding, topK: 3);

    if (results.Count == 0)
    {
        Console.WriteLine("No relevant chunks found.\n");
        continue;
    }

    // Step 8: Construct the prompt
    Console.WriteLine();
    string prompt = PromptBuilder.BuildGroundedPrompt(question, results);

    // Step 9: Send to LLM
    Console.WriteLine();
    var llmResponse = await llmClient.GenerateAsync(prompt);

    // Step 10-11: Display the answer
    Console.WriteLine();
    Console.WriteLine("╔══════════════════════════════════════════╗");
    Console.WriteLine("║              ANSWER                      ║");
    Console.WriteLine("╚══════════════════════════════════════════╝");
    Console.WriteLine();
    Console.WriteLine(llmResponse.Answer);
    Console.WriteLine();
    Console.WriteLine($"--- Cost: {llmResponse.TotalTokens} tokens ---");
    Console.WriteLine();
}

Console.WriteLine("Goodbye!");

// --- Helper: Create a sample document for testing ---
static async Task CreateSampleDocument(string path)
{
    const string sampleContent = """
        # Company Policy Handbook

        ## Paid Time Off (PTO)

        All full-time employees receive 20 days of paid time off per year. PTO accrues at a rate 
        of 1.67 days per month. New employees begin accruing PTO from their first day of employment.

        Employees may carry over up to 5 days of unused PTO to the following calendar year. 
        Any PTO beyond 5 days is forfeited on December 31st. Managers must approve PTO carryover 
        requests by November 15th of each year.

        Part-time employees working more than 20 hours per week receive 10 days of PTO per year. 
        Part-time employees are not eligible for PTO carryover.

        ## Remote Work Policy

        Employees may work remotely up to 3 days per week with manager approval. Full remote 
        arrangements require VP-level approval and are evaluated on a case-by-case basis.

        Remote employees must maintain core hours of 10 AM to 3 PM in their local time zone. 
        All remote employees must have a dedicated workspace and reliable internet connection 
        with minimum 50 Mbps download speed.

        Equipment for remote work (monitor, keyboard, headset) is provided by the company up to 
        a $500 allowance per year.

        ## Medical Insurance

        Full-time employees are eligible for medical insurance coverage. Coverage begins on the 
        first day of the month following 30 days of continuous employment.

        Three plan tiers are available:
        - Bronze: $150/month employee contribution, $3000 deductible
        - Silver: $250/month employee contribution, $1500 deductible  
        - Gold: $400/month employee contribution, $500 deductible

        The company covers 70% of the premium for all tiers. Dependents may be added at 
        additional cost.

        ## Expense Reimbursement

        Business expenses are reimbursed within 30 days of submission through the expense 
        management system. All expenses over $50 require manager approval. Expenses over $500 
        require VP approval.

        Travel expenses are reimbursed at the following rates:
        - Mileage: $0.655 per mile (IRS standard rate)
        - Hotel: Up to $200 per night (higher in NYC, SF, and DC — up to $350)
        - Meals: Up to $75 per day

        ## Performance Reviews

        Performance reviews are conducted bi-annually in June and December. Each review includes 
        a self-assessment, peer feedback (minimum 3 reviewers), and manager assessment.

        Ratings are on a 5-point scale:
        1. Does Not Meet Expectations
        2. Partially Meets Expectations
        3. Meets Expectations
        4. Exceeds Expectations
        5. Significantly Exceeds Expectations

        Employees rated 4 or above are eligible for a performance bonus of 5-15% of base salary. 
        Employees rated 1 for two consecutive reviews may be placed on a Performance Improvement Plan (PIP).
        """;

    await File.WriteAllTextAsync(path, sampleContent);
    Console.WriteLine($"Sample document created at: {path}\n");
}
```

---

## The Flow in Plain English

Let's step back from the code and describe what happens when this program runs:

### Ingestion Phase (offline, runs once per document)

1. **Load:** We read a document file from disk. In production, this could be a PDF parser, an API crawler, or a database export. The point is: we get the raw text.

2. **Chunk:** We split the document into smaller pieces. Each piece covers one topic and makes sense when read alone. We use section headers as natural boundaries. If a section is too long, we sub-chunk at paragraph boundaries.

3. **Embed:** We send each chunk's text to the OpenAI embedding API. For each chunk, we get back 1,536 numbers that represent the meaning of that text. We do this in batches for efficiency.

4. **Store:** We save each chunk (original text + embedding vector + metadata) into PostgreSQL. The pgvector extension lets us store the vector as a native column type and create indexes for fast similarity search.

### Query Phase (real-time, runs per user question)

5. **Question:** The user types a question in natural language.

6. **Embed question:** We send the question to the same embedding API. We get back a vector that represents the meaning of the question.

7. **Retrieve:** We ask pgvector to find the chunks whose embedding vectors are most similar to the question's vector. This is a SQL query with a cosine distance operator. PostgreSQL uses its HNSW index to do this in milliseconds.

8. **Construct prompt:** We take the retrieved chunks and build a prompt that says: *"Here is context from our documents. Here is the question. Answer using only the context. Cite your sources."*

9. **Generate:** We send this prompt to the LLM (GPT-4o-mini). The LLM reads the context we provided and writes an answer based on that context. It doesn't search our database. It doesn't access the internet. It only reads what we gave it.

10. **Display:** We show the answer to the user.

### What the LLM Sees vs. What It Doesn't

The LLM sees:
- The 3 most relevant chunks from our document
- The user's question
- Instructions about how to answer

The LLM does NOT see:
- The full document
- The database
- Previous questions
- Any information outside the prompt

This is the entire point of RAG: **we control what information the LLM has access to by controlling what we put in the prompt.** The LLM is a reader and writer. We are the librarian who finds the right books.

---

## ✅ Module 5 Complete

You have now built a complete RAG pipeline from scratch:

- **Ingestion:** Load → Chunk → Embed → Store
- **Query:** Question → Embed → Retrieve → Prompt → Generate → Display

Every component is explicit. There are no framework abstractions hiding what happens. You can see exactly where each piece of data flows, where each API call happens, and where each architectural decision is made.

This is the pipeline that Semantic Kernel, LangChain, and every other RAG framework automate. Now that you've built it manually, you understand what those frameworks are doing — and you can evaluate whether their abstractions help or hurt your specific use case.

Next: **Module 6 — What LLM Is and Isn't Doing**
