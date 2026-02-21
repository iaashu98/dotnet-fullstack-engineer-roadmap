# Module 8 — System Design & Production Awareness

> *"A RAG system in production is not the console app you built in Module 5 deployed to a server. It is an asynchronous data pipeline, a real-time query service, a monitoring system, and a cost center — all running in concert."*

---

## Why This Module Matters

Building a working RAG pipeline is one thing. Operating it in production — where documents change daily, embeddings cost money, users expect sub-second responses, and wrong answers have business consequences — is an entirely different engineering challenge.

This module covers the production concerns that turn a prototype into a system you can deploy, monitor, and maintain long-term.

---

## 1. Ingestion Pipeline Design

### The Problem with Synchronous Ingestion

In Module 5, ingestion was synchronous: load → chunk → embed → store, all in one execution path. This works for a demo. In production, it breaks:

- A 500-page PDF takes minutes to chunk and embed
- Embedding API calls can fail, timeout, or rate-limit
- Database writes can fail mid-batch, leaving partial state
- The user uploading the document sees a loading spinner for minutes

### The Architecture: Async Ingestion Pipeline

```
Document Upload → Validation → Queue → Worker → [Chunk → Embed → Store] → Notify
         ↓
   Return "accepted" immediately (HTTP 202)
```

The upload endpoint accepts the document, validates it, and puts a job on a message queue (RabbitMQ, AWS SQS, or even a PostgreSQL-backed queue). The endpoint returns HTTP 202 (Accepted) immediately.

A background worker picks up the job and processes it asynchronously: chunking, embedding, storing. If any step fails, the worker retries (with backoff). When complete, it updates the document's status to "ready."

### C# Architecture

```csharp
/// <summary>
/// The ingestion pipeline processes documents asynchronously.
/// In production, this would be a hosted service or a separate worker process.
/// </summary>
public sealed class IngestionPipeline
{
    private readonly IChunkingStrategy _chunker;
    private readonly EmbeddingClient _embedder;
    private readonly VectorStore _store;
    private readonly ILogger<IngestionPipeline> _logger;

    public IngestionPipeline(
        IChunkingStrategy chunker,
        EmbeddingClient embedder,
        VectorStore store,
        ILogger<IngestionPipeline> logger)
    {
        _chunker = chunker;
        _embedder = embedder;
        _store = store;
        _logger = logger;
    }

    /// <summary>
    /// Processes a single document through the full ingestion pipeline.
    /// Designed to be called from a background worker / message consumer.
    /// </summary>
    public async Task<IngestionResult> ProcessDocumentAsync(
        string documentId, string content, string fileName,
        DocumentMetadata metadata, CancellationToken ct = default)
    {
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        try
        {
            // Step 1: Chunk
            _logger.LogInformation("Chunking document {DocumentId} ({FileName})",
                documentId, fileName);
            
            var chunks = _chunker.Chunk(content, documentId, fileName);
            _logger.LogInformation("Produced {ChunkCount} chunks", chunks.Count);

            // Step 2: Embed (with retry and rate limiting)
            _logger.LogInformation("Embedding {ChunkCount} chunks", chunks.Count);
            
            var texts = chunks.Select(c => c.Content).ToList();
            var embeddings = await EmbedWithRetryAsync(texts, ct);

            // Step 3: Store (transactional)
            _logger.LogInformation("Storing {ChunkCount} chunks in vector store", chunks.Count);
            
            var records = chunks.Select((chunk, i) => new ChunkRecord
            {
                Id = Guid.NewGuid(),
                Embedding = embeddings[i],
                Content = chunk.Content,
                DocumentId = Guid.Parse(documentId),
                DocumentName = fileName,
                ChunkIndex = chunk.ChunkIndex,
                SectionHeading = chunk.SectionHeading,
                ContentType = metadata.ContentType,
                Department = metadata.Department
            }).ToList();

            await _store.InsertChunksBatchAsync(records, ct);

            stopwatch.Stop();
            
            _logger.LogInformation(
                "Ingestion complete for {DocumentId}: {ChunkCount} chunks in {ElapsedMs}ms",
                documentId, chunks.Count, stopwatch.ElapsedMilliseconds);

            return new IngestionResult
            {
                DocumentId = documentId,
                ChunksCreated = chunks.Count,
                ProcessingTimeMs = stopwatch.ElapsedMilliseconds,
                Success = true
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Ingestion failed for document {DocumentId}", documentId);
            
            return new IngestionResult
            {
                DocumentId = documentId,
                Success = false,
                Error = ex.Message
            };
        }
    }

    /// <summary>
    /// Embeds texts with exponential backoff retry for rate limiting.
    /// OpenAI has rate limits; this handles 429 responses gracefully.
    /// </summary>
    private async Task<float[][]> EmbedWithRetryAsync(
        IReadOnlyList<string> texts,
        CancellationToken ct,
        int maxRetries = 3)
    {
        for (int attempt = 0; attempt <= maxRetries; attempt++)
        {
            try
            {
                return await _embedder.EmbedBatchAsync(texts, ct);
            }
            catch (HttpRequestException ex) when (
                ex.StatusCode == System.Net.HttpStatusCode.TooManyRequests &&
                attempt < maxRetries)
            {
                int delayMs = (int)Math.Pow(2, attempt) * 1000; // 1s, 2s, 4s
                _logger.LogWarning(
                    "Rate limited. Retrying in {DelayMs}ms (attempt {Attempt}/{Max})",
                    delayMs, attempt + 1, maxRetries);
                
                await Task.Delay(delayMs, ct);
            }
        }

        throw new InvalidOperationException("Embedding failed after max retries");
    }
}

public sealed class DocumentMetadata
{
    public string? ContentType { get; init; }
    public string? Department { get; init; }
    public string? TenantId { get; init; }
}

public sealed class IngestionResult
{
    public required string DocumentId { get; init; }
    public int ChunksCreated { get; init; }
    public long ProcessingTimeMs { get; init; }
    public bool Success { get; init; }
    public string? Error { get; init; }
}
```

---

## 2. Background Embedding Workers

### Worker Design with IHostedService

```csharp
/// <summary>
/// Background service that processes document ingestion jobs from a queue.
/// Runs as an IHostedService in your ASP.NET Core application.
/// </summary>
public sealed class IngestionWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<IngestionWorker> _logger;
    private readonly Channel<IngestionJob> _jobChannel;

    public IngestionWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<IngestionWorker> logger,
        Channel<IngestionJob> jobChannel)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _jobChannel = jobChannel;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Ingestion worker started");

        await foreach (var job in _jobChannel.Reader.ReadAllAsync(stoppingToken))
        {
            using var scope = _scopeFactory.CreateScope();
            var pipeline = scope.ServiceProvider.GetRequiredService<IngestionPipeline>();

            _logger.LogInformation("Processing ingestion job for document {DocumentId}",
                job.DocumentId);

            await pipeline.ProcessDocumentAsync(
                job.DocumentId, job.Content, job.FileName,
                job.Metadata, stoppingToken);
        }
    }
}

public sealed class IngestionJob
{
    public required string DocumentId { get; init; }
    public required string Content { get; init; }
    public required string FileName { get; init; }
    public required DocumentMetadata Metadata { get; init; }
}
```

### Key Design Decisions

- **Concurrency:** How many documents to process in parallel? Depends on your embedding API rate limits. OpenAI allows ~3,500 requests per minute. Processing 5 documents in parallel with 20 chunks each = 100 embedding calls = well within limits.

- **Batch size:** Embed in batches of 50-100 chunks per API call to minimize latency and API call overhead.

- **Failure handling:** If embedding fails for one chunk, do you fail the entire document or skip that chunk? Usually fail the document and retry, because partial ingestion means partial retrieval.

- **Idempotency:** What happens if the same document is submitted twice? Delete old chunks for that document_id before inserting new ones. Wrap in a transaction.

---

## 3. Re-Embedding Strategy

### When You Must Re-Embed

1. **Switching embedding models.** If you change from `text-embedding-3-small` to `text-embedding-3-large`, ALL existing embeddings must be regenerated. Old and new embeddings are incompatible.

2. **Upgrading model versions.** When a new version of your embedding model is released, the vector space may have shifted. You may need to re-embed for consistency.

3. **Changing chunking strategy.** If you improve your chunking (e.g., switching from fixed to section-based), you need new chunks, which need new embeddings.

### Implementation Approach

```sql
-- Track embedding model version per chunk
-- When re-embedding, you can process in phases:

-- 1. Add new embeddings alongside old ones
ALTER TABLE chunks ADD COLUMN embedding_v2 vector(3072);

-- 2. Backfill new embeddings (run via background worker)
UPDATE chunks SET embedding_v2 = @newEmbedding WHERE id = @chunkId;

-- 3. When fully backfilled, switch queries to use embedding_v2
-- 4. Drop old column
ALTER TABLE chunks DROP COLUMN embedding;
ALTER TABLE chunks RENAME COLUMN embedding_v2 TO embedding;
```

### The Safer Approach: Versioned Embedding Tables

```sql
-- Instead of modifying the column, use a separate table
CREATE TABLE chunk_embeddings (
    chunk_id        UUID NOT NULL REFERENCES chunks(id),
    model_name      TEXT NOT NULL,
    model_version   INT NOT NULL,
    embedding       vector(1536) NOT NULL,
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    PRIMARY KEY (chunk_id, model_name, model_version)
);

-- Query uses specific version
SELECT c.content, c.document_name,
       1 - (ce.embedding <=> @queryEmbedding) AS similarity
FROM chunks c
JOIN chunk_embeddings ce ON c.id = ce.chunk_id
WHERE ce.model_name = 'text-embedding-3-small'
  AND ce.model_version = 2
ORDER BY ce.embedding <=> @queryEmbedding
LIMIT 5;
```

This lets you run old and new embeddings simultaneously, compare results, and switch over when confident.

---

## 4. Versioning Embeddings

### Why Version

Between January and June, you used `text-embedding-3-small`. In July, you switch to `text-embedding-3-large` for better quality. But re-embedding 5 million chunks takes days.

During the transition, you need to:
- Serve queries using old embeddings for chunks not yet re-embedded
- Serve queries using new embeddings for chunks already re-embedded
- Track which embedding model each chunk uses
- Ensure the query embedding model matches the stored embedding model

### Best Practice

- **Always store the embedding model name and version** alongside each embedding
- **Never mix embedding models in a single similarity search** — compare apples to apples
- **Plan re-embedding as a scheduled background job**, not a one-time migration
- **Test new embeddings on a sample** before committing to a full re-embargo

---

## 5. Caching Retrieval Results

### Why Cache

The retrieval pipeline involves:
1. Embedding the query (~100ms, costs per API call)
2. Vector search in PostgreSQL (~10-50ms)
3. Optionally reranking (~200ms)

If multiple users ask the same or similar questions, you're repeating this work.

### What to Cache

| Cacheable | Cache Key | TTL |
|-----------|-----------|-----|
| Query embeddings | Hash of query text + model | Long (embeddings are deterministic) |
| Retrieval results | Hash of query embedding + filters | Short (underlying data may change) |
| LLM responses | Hash of full prompt | Short (context may be stale) |

### Implementation Pattern

```csharp
public sealed class CachedRetrievalService
{
    private readonly VectorStore _store;
    private readonly EmbeddingClient _embedder;
    private readonly IDistributedCache _cache;
    
    public async Task<List<SearchResult>> RetrieveAsync(
        string query, string? contentType, CancellationToken ct)
    {
        // Cache key based on query text and filters
        string cacheKey = $"retrieval:{ComputeHash(query)}:{contentType ?? "all"}";
        
        // Check cache first
        var cached = await _cache.GetStringAsync(cacheKey, ct);
        if (cached is not null)
            return JsonSerializer.Deserialize<List<SearchResult>>(cached)!;
        
        // Cache miss: embed and search
        var queryEmbedding = await _embedder.EmbedSingleAsync(query, ct);
        var results = await _store.RetrieveAsync(
            queryEmbedding, topK: 5, contentTypeFilter: contentType, ct: ct);
        
        // Cache for 5 minutes
        await _cache.SetStringAsync(
            cacheKey,
            JsonSerializer.Serialize(results),
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5) },
            ct);
        
        return results;
    }
    
    private static string ComputeHash(string input)
        => Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(input)))[..16];
}
```

### Cache Invalidation

Invalidate retrieval cache when:
- New documents are ingested
- Existing documents are updated or deleted
- Embedding model is changed

This is the classic "cache invalidation is hard" problem. A simple TTL-based cache (5-15 minutes) is usually sufficient. Users can tolerate a few minutes of stale results.

---

## 6. Monitoring Retrieval Quality

### What to Monitor

| Metric | What It Tells You | How to Measure |
|--------|-------------------|----------------|
| **Average similarity score** | Are retrieved chunks generally relevant? | Log the top-K similarity scores per query |
| **Zero-result queries** | Are users asking about topics you haven't ingested? | Count queries with no results above threshold |
| **Low-similarity queries** | Is retrieval quality degrading? | Alert when avg top-K similarity drops below baseline |
| **Retrieval latency (p50, p95, p99)** | Is search performance acceptable? | Instrument the vector search query |
| **Embedding API latency** | Is the embedding provider healthy? | Instrument the embedding HTTP call |
| **Chunk count per document type** | Is the corpus growing as expected? | Periodic query on chunk counts by content_type |
| **User feedback (thumbs up/down)** | Are users satisfied with answers? | Track explicit feedback signals |

### Logging for Observability

```csharp
/// <summary>
/// Wraps the retrieval pipeline with structured logging for observability.
/// In production, these logs feed into your monitoring stack (CloudWatch, Datadog, etc.)
/// </summary>
public async Task<List<SearchResult>> RetrieveWithTelemetry(
    string query, float[] queryEmbedding, CancellationToken ct)
{
    var sw = System.Diagnostics.Stopwatch.StartNew();
    
    var results = await _store.RetrieveAsync(queryEmbedding, topK: 5, ct: ct);
    
    sw.Stop();
    
    _logger.LogInformation(
        "RAG Retrieval: query_length={QueryLength} " +
        "results={ResultCount} " +
        "top_similarity={TopSimilarity:F4} " +
        "avg_similarity={AvgSimilarity:F4} " +
        "min_similarity={MinSimilarity:F4} " +
        "latency_ms={LatencyMs}",
        query.Length,
        results.Count,
        results.Count > 0 ? results[0].Similarity : 0,
        results.Count > 0 ? results.Average(r => r.Similarity) : 0,
        results.Count > 0 ? results.Min(r => r.Similarity) : 0,
        sw.ElapsedMilliseconds);
    
    // Alert if retrieval quality is low
    if (results.Count == 0 || results[0].Similarity < 0.5)
    {
        _logger.LogWarning(
            "Low retrieval quality: query='{Query}' top_similarity={TopSimilarity:F4}",
            query[..Math.Min(100, query.Length)],
            results.Count > 0 ? results[0].Similarity : 0);
    }

    return results;
}
```

---

## 7. Cost Optimization Strategies

### Where Costs Come From

| Component | Cost Driver | Typical Cost |
|-----------|------------|--------------|
| **Embedding API** | Per-token usage | ~$0.02 per 1M tokens (OpenAI small) |
| **LLM API** | Per-token usage (input + output) | ~$0.15-$15 per 1M tokens depending on model |
| **PostgreSQL** | Storage, compute, IOPS | $50-500/month depending on size |
| **Network** | API calls to embedding/LLM providers | Negligible |

### Cost Reduction Strategies

1. **Use smaller embedding models** where quality is sufficient. `text-embedding-3-small` (1,536 dims) is 5x cheaper than `text-embedding-3-large` (3,072 dims) and sufficient for most use cases.

2. **Use cheaper LLMs for simple queries.** GPT-4o-mini is ~30x cheaper than GPT-4o. For straightforward factual Q&A on retrieved context, the cheaper model often produces identical results.

3. **Cache query embeddings.** Same query text always produces the same embedding. Cache it.

4. **Batch embedding calls.** One API call with 100 texts is cheaper (in latency, not tokens) than 100 individual calls.

5. **Filter before vector search.** Metadata filtering reduces the search space, which means faster queries and potentially better index usage.

6. **Monitor token usage.** Track prompt_tokens and completion_tokens per request. Large prompts (many retrieved chunks) cost more. Reduce top-K if you're retrieving too many chunks.

7. **Use local embedding models** for high-volume, low-latency scenarios. Ollama with `nomic-embed-text` costs $0 per call (just compute).

---

## 8. Scaling Considerations

### Vertical Scaling (Single Node)

pgvector on a single PostgreSQL instance handles:
- Up to ~5 million vectors with good query latency (<100ms)
- HNSW index build time scales with data size and `ef_construction`
- Memory: HNSW indexes are memory-resident; plan ~1.5x the raw data size for the index

### When to Scale Out

Consider a dedicated vector database when:
- You exceed 10M+ vectors
- You need sub-10ms query latency at scale
- You need multi-region replication for vector search specifically
- Your embedding dimensions exceed 2048 (higher-dimensional vectors stress pgvector more)

### Read Replicas

For read-heavy RAG workloads (many queries, few ingestions):
- Put a PostgreSQL read replica in front of your vector search queries
- Ingestion writes go to the primary
- Query reads go to the replica
- Replication lag is typically <1 second — acceptable for most RAG use cases

### Connection Pooling

Use pgBouncer or NpgsqlDataSource connection pooling. RAG query workloads are often bursty (many users ask questions at once), and opening new PostgreSQL connections is expensive.

---

## Production Checklist

Before deploying a RAG system to production, verify:

| Category | Item | Status |
|----------|------|--------|
| **Data** | Chunking strategy produces coherent, self-contained chunks | ☐ |
| **Data** | Metadata columns populated for filtering | ☐ |
| **Data** | Embedding model name stored with each chunk | ☐ |
| **Pipeline** | Ingestion runs asynchronously via background worker | ☐ |
| **Pipeline** | Embedding API calls have retry with backoff | ☐ |
| **Pipeline** | Failed ingestions are logged and retried | ☐ |
| **Storage** | HNSW index created on embedding column | ☐ |
| **Storage** | B-tree indexes on metadata filter columns | ☐ |
| **Query** | Metadata filtering applied before vector search | ☐ |
| **Query** | Similarity threshold set (no junk results returned) | ☐ |
| **Prompt** | Grounding instruction prevents hallucination | ☐ |
| **Prompt** | Citation instruction produces verifiable sources | ☐ |
| **Monitoring** | Retrieval latency tracked (p50, p95, p99) | ☐ |
| **Monitoring** | Similarity scores logged per query | ☐ |
| **Monitoring** | Zero-result and low-quality queries alert | ☐ |
| **Cost** | Token usage tracked per query | ☐ |
| **Security** | Tenant isolation enforced in retrieval queries | ☐ |
| **Security** | API keys stored in secrets manager, not code | ☐ |

---

## ✅ Module 8 Complete

You now understand:

- **Ingestion pipelines** must be asynchronous with retry logic
- **Background workers** process documents independently from the API
- **Re-embedding** is a planned operation, not an afterthought
- **Caching** query embeddings and retrieval results reduces cost and latency
- **Monitoring** retrieval quality (not just uptime) is essential
- **Costs** are dominated by LLM token usage; optimize model choice and context size
- **Scaling** starts with pgvector and moves to dedicated vector DBs only when needed

Next: **Module 9 — Interview Readiness**
