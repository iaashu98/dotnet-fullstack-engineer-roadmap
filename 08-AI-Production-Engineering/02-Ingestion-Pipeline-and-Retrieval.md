AI_RAG_PHASE2_IMPLEMENTATION_GUIDE.txt
FILE PART 2 OF 5


=========================================
SECTION 3 -- DOCUMENT INGESTION PIPELINE
=========================================

The ingestion pipeline is the offline phase of RAG. It runs before
any user queries. Its job is to take your source documents, break
them into chunks, convert each chunk into a vector embedding, and
store everything in PostgreSQL with pgvector.


3.1 PostgreSQL with pgvector Setup
------------------------------------

Before writing ingestion code, you need a PostgreSQL database with
the pgvector extension.

    SQL to initialize:

    CREATE EXTENSION IF NOT EXISTS vector;

    CREATE SCHEMA IF NOT EXISTS rag;

    CREATE TABLE rag.document_chunks (
        id              UUID PRIMARY KEY DEFAULT gen_random_uuid(),
        document_id     TEXT NOT NULL,
        chunk_index     INTEGER NOT NULL,
        content         TEXT NOT NULL,
        embedding       vector(1024) NOT NULL,
        metadata        JSONB NOT NULL DEFAULT '{}',
        created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
        updated_at      TIMESTAMPTZ NOT NULL DEFAULT now(),

        UNIQUE (document_id, chunk_index)
    );

    CREATE INDEX idx_chunks_embedding
        ON rag.document_chunks
        USING ivfflat (embedding vector_cosine_ops)
        WITH (lists = 100);

    CREATE INDEX idx_chunks_document_id
        ON rag.document_chunks (document_id);

    CREATE INDEX idx_chunks_metadata
        ON rag.document_chunks
        USING gin (metadata);

Line-by-line explanation:

    vector(1024): This column stores 1024-dimensional vectors.
    The number 1024 MUST match the output dimensions of your
    embedding model. Amazon Titan Embeddings V2 produces 1024
    dimensions. If you switch embedding models, you must change
    this column and re-embed all documents.

    document_id: A string identifier for the source document.
    This could be a file path, a URL, or a custom identifier.
    It allows you to delete and re-ingest a specific document
    without affecting others.

    chunk_index: The position of this chunk within the document.
    Combined with document_id, it forms a UNIQUE constraint that
    enables idempotent re-ingestion. If you ingest the same
    document again, existing chunks are replaced, not duplicated.

    content: The original text of this chunk. Stored alongside the
    embedding so that retrieval can return the actual text without
    a secondary lookup.

    metadata (JSONB): Flexible storage for metadata like source
    file name, page number, section title, document version, tenant
    ID, or access control tags. JSONB is used because metadata
    schema varies across document types.

    ivfflat index: This is the vector index that enables fast
    approximate nearest-neighbor search. Without it, every query
    would require comparing the query vector against every single
    row -- O(n) per query.

    lists = 100: The IVF (Inverted File) index partitions the
    vector space into 100 clusters. At query time, only the most
    relevant clusters are searched. The rule of thumb is
    lists = sqrt(row_count). For 10,000 chunks, use 100. For
    1,000,000 chunks, use 1,000. You rebuild the index as your
    data grows.

    vector_cosine_ops: Specifies that the index is optimized for
    cosine distance operations. This must match the similarity
    function you use in queries.

    gin index on metadata: Enables fast filtering on metadata
    fields. For example, filtering by tenant_id or document_type
    before performing vector search.

Why a UNIQUE constraint on (document_id, chunk_index):
    This is the foundation of idempotent ingestion. When you
    re-ingest a document, you use UPSERT (INSERT ON CONFLICT
    UPDATE). Chunks that already exist are updated with new
    content and embeddings. This prevents duplicate entries and
    makes your ingestion pipeline safely re-runnable.


3.2 Chunking Strategies
--------------------------

Chunking is the process of splitting a document into smaller pieces.
This is one of the most impactful decisions in a RAG system.

Why chunking is necessary:

    1. Embedding models have input limits (Titan: 8,192 tokens).
       Documents can be much larger.

    2. Smaller chunks produce more precise embeddings. A 50-word
       paragraph about API rate limiting will produce a vector
       tightly focused on that topic. A 5,000-word document will
       produce a vector that is a diluted average of all topics.

    3. Retrieval is more precise with smaller chunks. When the
       user asks about rate limiting, you want to return the
       specific paragraph about rate limiting, not the entire
       document.

Three chunking strategies (simplest to most sophisticated):

    STRATEGY 1: FIXED-SIZE CHUNKING
    Split text into chunks of N characters (or tokens) with
    optional overlap.

        public static List<string> ChunkBySize(
            string text,
            int chunkSize = 500,
            int overlap = 100)
        {
            var chunks = new List<string>();
            var position = 0;

            while (position < text.Length)
            {
                var length = Math.Min(chunkSize, text.Length - position);
                var chunk = text.Substring(position, length);
                chunks.Add(chunk.Trim());
                position += chunkSize - overlap;
            }

            return chunks;
        }

    chunkSize = 500: Each chunk is approximately 500 characters
    (roughly 100-125 tokens). This is a reasonable default for
    general-purpose documents.

    overlap = 100: Each chunk overlaps with the previous chunk by
    100 characters. This prevents information loss at chunk
    boundaries.

    Why overlap matters: Consider a sentence that starts at
    character 480 and ends at character 530. Without overlap, this
    sentence is split across two chunks, and neither chunk contains
    the complete sentence. With 100-character overlap, the next
    chunk starts at character 400, capturing the complete sentence.

    When to use: Quick prototyping. Documents with no clear
    structural boundaries.

    STRATEGY 2: SENTENCE-BASED CHUNKING
    Split on sentence boundaries, then group sentences until a
    size limit is reached.

        public static List<string> ChunkBySentence(
            string text,
            int maxChunkTokens = 400,
            int overlapSentences = 2)
        {
            var sentences = SplitIntoSentences(text);
            var chunks = new List<string>();
            var currentChunk = new List<string>();
            var currentTokenCount = 0;

            foreach (var sentence in sentences)
            {
                var sentenceTokens = EstimateTokenCount(sentence);

                if (currentTokenCount + sentenceTokens > maxChunkTokens
                    && currentChunk.Count > 0)
                {
                    chunks.Add(string.Join(" ", currentChunk));

                    // Keep last N sentences for overlap
                    var overlapStart = Math.Max(0,
                        currentChunk.Count - overlapSentences);
                    currentChunk = currentChunk
                        .Skip(overlapStart)
                        .ToList();
                    currentTokenCount = currentChunk
                        .Sum(s => EstimateTokenCount(s));
                }

                currentChunk.Add(sentence);
                currentTokenCount += sentenceTokens;
            }

            if (currentChunk.Count > 0)
            {
                chunks.Add(string.Join(" ", currentChunk));
            }

            return chunks;
        }

        private static int EstimateTokenCount(string text)
        {
            // Rough estimation: 1 token per 4 characters for English
            return text.Length / 4;
        }

    Why sentence-based is better: Chunks always contain complete
    sentences. No sentence is split across chunks. This produces
    higher-quality embeddings because the embedding model receives
    coherent, self-contained text.

    overlapSentences = 2: The last 2 sentences of each chunk are
    repeated at the start of the next chunk. This maintains context
    continuity across chunk boundaries.

    When to use: Documentation, articles, knowledge base content.
    Any text with natural sentence structure.

    STRATEGY 3: RECURSIVE / STRUCTURAL CHUNKING
    Split based on document structure: headings, sections,
    paragraphs, then sentences.

    The approach:
    1. First try to split on section headers (## or ===).
    2. If a section is still too large, split on paragraph breaks.
    3. If a paragraph is still too large, split on sentence
       boundaries.
    4. If a sentence is too large (rare), fall back to fixed-size.

    This preserves the greatest semantic coherence because each
    chunk corresponds to a structural unit of the document.

    When to use: Well-structured documents like technical
    documentation, policy manuals, API specs. Best for production.

Choosing chunk size -- practical guidelines:

    TOO SMALL (under 100 tokens):
    Chunks lack context. "30-second deadline" means nothing
    without the surrounding text about webhook handlers.
    Retrieval returns many fragments that individually say little.

    TOO LARGE (over 1000 tokens):
    Chunks cover multiple topics. The embedding becomes a diluted
    average. Retrieval is imprecise -- you get chunks where only
    one sentence is relevant and the rest is noise. Also consumes
    excessive context window space.

    SWEET SPOT (200-500 tokens):
    Enough text for meaningful context. Specific enough for
    precise retrieval. Reasonable context window consumption.

    Start with 400 tokens and 50-token overlap. Measure retrieval
    quality. Adjust based on your data.


3.3 Embedding Generation Service
-----------------------------------

The BedrockEmbeddingService implements IEmbeddingService:

    public sealed class BedrockEmbeddingService : IEmbeddingService
    {
        private readonly AmazonBedrockRuntimeClient _client;
        private readonly BedrockOptions _options;
        private readonly ILogger<BedrockEmbeddingService> _logger;

        public BedrockEmbeddingService(
            IOptions<BedrockOptions> options,
            ILogger<BedrockEmbeddingService> logger)
        {
            _options = options.Value;
            _logger = logger;
            _client = new AmazonBedrockRuntimeClient(
                new AmazonBedrockRuntimeConfig
                {
                    RegionEndpoint = RegionEndpoint
                        .GetBySystemName(_options.Region)
                });
        }

        public async Task<float[]> GenerateEmbeddingAsync(
            string text,
            CancellationToken cancellationToken = default)
        {
            var requestBody = JsonSerializer.Serialize(new
            {
                inputText = text,
                dimensions = 1024,
                normalize = true
            });

            var request = new InvokeModelRequest
            {
                ModelId = _options.EmbeddingModelId,
                ContentType = "application/json",
                Accept = "application/json",
                Body = new MemoryStream(
                    Encoding.UTF8.GetBytes(requestBody))
            };

            var response = await _client.InvokeModelAsync(
                request, cancellationToken);

            using var reader = new StreamReader(response.Body);
            var responseJson = await reader.ReadToEndAsync(
                cancellationToken);

            var result = JsonSerializer.Deserialize<TitanEmbeddingResponse>(
                responseJson);

            return result?.Embedding
                ?? throw new InvalidOperationException(
                    "Bedrock returned null embedding");
        }

        public async Task<IReadOnlyList<float[]>> GenerateEmbeddingsAsync(
            IReadOnlyList<string> texts,
            CancellationToken cancellationToken = default)
        {
            // Titan Embeddings does not support batch requests,
            // so we parallelize individual calls with controlled
            // concurrency to avoid rate limiting.

            var semaphore = new SemaphoreSlim(5); // Max 5 concurrent
            var tasks = texts.Select(async text =>
            {
                await semaphore.WaitAsync(cancellationToken);
                try
                {
                    return await GenerateEmbeddingAsync(
                        text, cancellationToken);
                }
                finally
                {
                    semaphore.Release();
                }
            });

            var results = await Task.WhenAll(tasks);

            _logger.LogInformation(
                "Generated {Count} embeddings", results.Length);

            return results;
        }
    }

    // DTO for deserializing Titan Embeddings response
    internal sealed class TitanEmbeddingResponse
    {
        [JsonPropertyName("embedding")]
        public float[] Embedding { get; set; } = Array.Empty<float>();
    }

Key implementation decisions explained:

    Why direct SDK instead of Semantic Kernel for embeddings:
    The Semantic Kernel's Bedrock connector may not fully support
    all embedding models or their parameters. Using the AWS SDK
    directly gives you full control over the request payload
    (dimensions, normalization) and response parsing.

    dimensions = 1024: Explicitly sets the output dimension. Must
    match the vector(1024) column in PostgreSQL.

    normalize = true: Normalizes the vector to unit length. This
    means cosine similarity and dot product produce the same
    result, which simplifies your similarity calculations and
    index configuration.

    SemaphoreSlim(5): Controls concurrency for batch processing.
    Bedrock has per-model rate limits. Sending 100 concurrent
    requests will get you throttled (HTTP 429). The semaphore
    limits to 5 concurrent calls. Adjust based on your
    provisioned throughput.


3.4 Idempotent Ingestion Design
---------------------------------

The ingestion service must be safely re-runnable. If you ingest the
same document twice, it should update existing chunks, not create
duplicates.

    public sealed class IngestionService : IIngestionService
    {
        private readonly IEmbeddingService _embeddingService;
        private readonly IDocumentRepository _documentRepository;
        private readonly ILogger<IngestionService> _logger;

        public IngestionService(
            IEmbeddingService embeddingService,
            IDocumentRepository documentRepository,
            ILogger<IngestionService> logger)
        {
            _embeddingService = embeddingService;
            _documentRepository = documentRepository;
            _logger = logger;
        }

        public async Task IngestDocumentAsync(
            string documentId,
            string content,
            Dictionary<string, string> metadata,
            CancellationToken cancellationToken = default)
        {
            _logger.LogInformation(
                "Starting ingestion for document {DocumentId}",
                documentId);

            // Step 1: Chunk the document
            var chunks = TextChunker.ChunkBySentence(
                content,
                maxChunkTokens: 400,
                overlapSentences: 2);

            _logger.LogInformation(
                "Document {DocumentId} split into {ChunkCount} chunks",
                documentId, chunks.Count);

            // Step 2: Generate embeddings for all chunks
            var embeddings = await _embeddingService
                .GenerateEmbeddingsAsync(chunks, cancellationToken);

            // Step 3: Build chunk entities
            var chunkEntities = chunks.Select((text, index) =>
                new DocumentChunk
                {
                    DocumentId = documentId,
                    ChunkIndex = index,
                    Content = text,
                    Embedding = embeddings[index],
                    Metadata = metadata
                })
                .ToList();

            // Step 4: Upsert into database
            await _documentRepository.UpsertChunksAsync(
                chunkEntities, cancellationToken);

            // Step 5: Delete stale chunks
            // If the document previously had 10 chunks but now
            // has 7, delete chunks 7-9.
            await _documentRepository.DeleteChunksAfterIndexAsync(
                documentId, chunks.Count, cancellationToken);

            _logger.LogInformation(
                "Ingestion complete for document {DocumentId}: "
                + "{ChunkCount} chunks stored",
                documentId, chunks.Count);
        }
    }

Why Step 5 (delete stale chunks) exists:

    When a document is updated, it might produce fewer chunks than
    before. If the old version had 10 chunks and the new version
    has 7, chunks 0-6 are upserted (updated). But chunks 7, 8,
    and 9 from the old version remain in the database as stale data.
    They would be returned in search results even though they no
    longer exist in the current document. Deleting stale chunks
    ensures consistency.

The repository upsert implementation:

    public async Task UpsertChunksAsync(
        IReadOnlyList<DocumentChunk> chunks,
        CancellationToken cancellationToken)
    {
        const string sql = @"
            INSERT INTO rag.document_chunks
                (document_id, chunk_index, content, embedding,
                 metadata, updated_at)
            VALUES
                (@DocumentId, @ChunkIndex, @Content,
                 @Embedding::vector, @Metadata::jsonb, now())
            ON CONFLICT (document_id, chunk_index)
            DO UPDATE SET
                content = EXCLUDED.content,
                embedding = EXCLUDED.embedding,
                metadata = EXCLUDED.metadata,
                updated_at = now()";

        using var connection = new NpgsqlConnection(
            _options.ConnectionString);
        await connection.OpenAsync(cancellationToken);

        using var transaction = await connection
            .BeginTransactionAsync(cancellationToken);

        foreach (var chunk in chunks)
        {
            using var cmd = new NpgsqlCommand(sql, connection,
                transaction);

            cmd.Parameters.AddWithValue("DocumentId",
                chunk.DocumentId);
            cmd.Parameters.AddWithValue("ChunkIndex",
                chunk.ChunkIndex);
            cmd.Parameters.AddWithValue("Content",
                chunk.Content);
            cmd.Parameters.AddWithValue("Embedding",
                new Pgvector.Vector(chunk.Embedding));
            cmd.Parameters.AddWithValue("Metadata",
                JsonSerializer.Serialize(chunk.Metadata));

            await cmd.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    ON CONFLICT DO UPDATE: This is PostgreSQL's UPSERT. If a row
    with the same (document_id, chunk_index) already exists, it
    updates instead of inserting. This is what makes ingestion
    idempotent.

    Transaction wrapping: All chunks for a document are inserted
    in a single transaction. If embedding generation succeeds but
    the 50th insert fails, the entire batch rolls back. You do not
    end up with a partially ingested document.

    Pgvector.Vector: The Pgvector NuGet package provides this type,
    which correctly serializes a float array into PostgreSQL's
    native vector format.


3.5 Metadata Schema Design
----------------------------

Metadata is stored as JSONB and enables filtered retrieval. Design
your metadata schema based on your access patterns.

Example metadata schema:

    {
        "source": "internal-wiki",
        "file_name": "api-rate-limiting.md",
        "section_title": "Rate Limit Configuration",
        "document_version": "3.2",
        "department": "engineering",
        "tenant_id": "acme-corp",
        "last_modified": "2025-11-15T10:30:00Z",
        "access_level": "internal"
    }

Why each field:

    source: Enables filtering by data source. "Show me results
    only from the internal wiki, not from Slack archives."

    file_name: For citation. The response can say "According to
    api-rate-limiting.md..."

    section_title: Provides additional context to the LLM. The
    chunk text alone might lack context about which section it
    came from.

    document_version: Enables filtering by version. "Only use the
    latest version of each document."

    tenant_id: CRITICAL for multi-tenancy. Every vector search
    MUST filter by tenant_id to prevent cross-tenant data leakage.

    access_level: For authorization-aware retrieval. A query from
    a public-facing chatbot should only retrieve "public" documents.

What breaks without proper metadata:
    Without tenant_id, a multi-tenant system leaks data between
    tenants. Without access_level, a public chatbot might retrieve
    and expose internal documents. Without source tracking, you
    cannot provide citations, and users cannot verify the
    information source.


3.6 The Ingestion API Endpoint
-------------------------------

    [ApiController]
    [Route("api/[controller]")]
    public class IngestionController : ControllerBase
    {
        private readonly IIngestionService _ingestionService;

        public IngestionController(IIngestionService ingestionService)
        {
            _ingestionService = ingestionService;
        }

        [HttpPost("documents")]
        public async Task<IActionResult> IngestDocument(
            [FromBody] IngestDocumentRequest request)
        {
            await _ingestionService.IngestDocumentAsync(
                request.DocumentId,
                request.Content,
                request.Metadata,
                HttpContext.RequestAborted);

            return Accepted(new
            {
                documentId = request.DocumentId,
                status = "ingested"
            });
        }

        [HttpDelete("documents/{documentId}")]
        public async Task<IActionResult> DeleteDocument(
            string documentId)
        {
            await _ingestionService.DeleteDocumentAsync(
                documentId,
                HttpContext.RequestAborted);

            return NoContent();
        }
    }

    Why Accepted (202) not Ok (200): In a production system,
    ingestion might be handled asynchronously via a message queue.
    Returning 202 signals "request received, processing will
    happen." This makes the API contract consistent whether you
    process synchronously now or asynchronously later.


=========================================
SECTION 3 DELIVERABLE
=========================================

At this point you have:
    - PostgreSQL with pgvector configured with proper schema
    - Three chunking strategies implemented
    - Embedding generation service calling Bedrock Titan
    - Idempotent ingestion pipeline with upsert and stale cleanup
    - Metadata schema designed for filtering and multi-tenancy
    - API endpoint for document ingestion


=========================================
SECTION 4 -- RETRIEVAL PIPELINE
=========================================


4.1 Query Embedding Generation
-------------------------------

When a user asks a question, the first step is converting that
question into a vector using the SAME embedding model used for
document ingestion.

    // Inside PgVectorRetrievalService
    public async Task<IReadOnlyList<RetrievedDocument>> RetrieveAsync(
        string query,
        RetrievalOptions options,
        CancellationToken cancellationToken = default)
    {
        // Step 1: Generate query embedding
        var queryEmbedding = await _embeddingService
            .GenerateEmbeddingAsync(query, cancellationToken);

        // Step 2: Search vector database
        var results = await SearchVectorDbAsync(
            queryEmbedding, options, cancellationToken);

        return results;
    }

Why the SAME model is critical:

    Embedding models create their own unique vector space. Titan
    Embeddings places "API rate limiting" at coordinates [0.23,
    -0.87, ...] in its 1024-dimensional space. A different model
    would place the same text at completely different coordinates.

    If you embed documents with Model A and query with Model B,
    similarity scores are meaningless. It is like searching a
    Spanish dictionary with English words -- the coordinate systems
    do not match.


4.2 Similarity Search with pgvector
-------------------------------------

The core retrieval query:

    private async Task<IReadOnlyList<RetrievedDocument>>
        SearchVectorDbAsync(
            float[] queryEmbedding,
            RetrievalOptions options,
            CancellationToken cancellationToken)
    {
        var sql = @"
            SELECT
                content,
                document_id,
                1 - (embedding <=> @QueryVector::vector) AS similarity,
                metadata
            FROM rag.document_chunks
            WHERE 1 - (embedding <=> @QueryVector::vector) >= @MinSimilarity
            ORDER BY embedding <=> @QueryVector::vector
            LIMIT @TopK";

        using var connection = new NpgsqlConnection(
            _options.ConnectionString);
        await connection.OpenAsync(cancellationToken);

        using var cmd = new NpgsqlCommand(sql, connection);
        cmd.Parameters.AddWithValue("QueryVector",
            new Pgvector.Vector(queryEmbedding));
        cmd.Parameters.AddWithValue("MinSimilarity",
            options.MinimumSimilarity);
        cmd.Parameters.AddWithValue("TopK", options.TopK);

        var results = new List<RetrievedDocument>();

        using var reader = await cmd.ExecuteReaderAsync(
            cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            results.Add(new RetrievedDocument
            {
                Content = reader.GetString(0),
                SourceId = reader.GetString(1),
                SimilarityScore = reader.GetDouble(2),
                Metadata = JsonSerializer
                    .Deserialize<Dictionary<string, string>>(
                        reader.GetString(3))
                    ?? new Dictionary<string, string>()
            });
        }

        return results;
    }

Operator explanation:

    <=>  This is pgvector's COSINE DISTANCE operator. It returns
    a value between 0 and 2, where 0 means identical vectors and
    2 means opposite vectors.

    1 - (embedding <=> query): Converts cosine distance to cosine
    similarity. Similarity of 1.0 means identical. Similarity of
    0.0 means unrelated. This is more intuitive for setting
    thresholds.

    ORDER BY embedding <=> query: Sorts results by distance
    (ascending = most similar first).

    WHERE similarity >= @MinSimilarity: Filters out results below
    the quality threshold. This prevents low-quality context from
    reaching the LLM.


4.3 Adding Metadata Filters
------------------------------

For multi-tenant systems, you MUST filter by tenant:

    var sql = @"
        SELECT
            content,
            document_id,
            1 - (embedding <=> @QueryVector::vector) AS similarity,
            metadata
        FROM rag.document_chunks
        WHERE metadata->>'tenant_id' = @TenantId
          AND 1 - (embedding <=> @QueryVector::vector) >= @MinSimilarity
        ORDER BY embedding <=> @QueryVector::vector
        LIMIT @TopK";

    cmd.Parameters.AddWithValue("TenantId",
        options.MetadataFilters["tenant_id"]);

Why the tenant filter comes BEFORE the similarity filter:

    PostgreSQL evaluates WHERE clauses and uses the metadata GIN
    index to narrow down to just that tenant's chunks. Only then
    does it perform the (more expensive) vector similarity search
    on the filtered set. This is both a correctness requirement
    (security) and a performance optimization.

What breaks without tenant filtering:
    Tenant A's query could retrieve Tenant B's internal documents.
    This is a data breach. In regulated industries (finance,
    healthcare), this is a compliance violation. Tenant filtering
    is NOT optional. It is a security boundary.


4.4 Hybrid Search
------------------

Pure vector search has a weakness: it can miss results where
exact terminology matters. For example, searching for "PCI-DSS
compliance" might return documents about "security standards"
(semantically similar) but miss the exact document titled
"PCI-DSS Compliance Checklist" where the term is critical.

Hybrid search combines vector search with keyword search:

    var sql = @"
        WITH vector_results AS (
            SELECT
                id,
                content,
                document_id,
                1 - (embedding <=> @QueryVector::vector) AS vector_score,
                metadata
            FROM rag.document_chunks
            WHERE metadata->>'tenant_id' = @TenantId
            ORDER BY embedding <=> @QueryVector::vector
            LIMIT @TopK * 2
        ),
        keyword_results AS (
            SELECT
                id,
                content,
                document_id,
                ts_rank(to_tsvector('english', content),
                    plainto_tsquery('english', @QueryText)) AS keyword_score,
                metadata
            FROM rag.document_chunks
            WHERE metadata->>'tenant_id' = @TenantId
              AND to_tsvector('english', content) @@
                  plainto_tsquery('english', @QueryText)
            LIMIT @TopK * 2
        )
        SELECT
            COALESCE(v.content, k.content) AS content,
            COALESCE(v.document_id, k.document_id) AS document_id,
            COALESCE(v.vector_score, 0) * 0.7
                + COALESCE(k.keyword_score, 0) * 0.3 AS combined_score,
            COALESCE(v.metadata, k.metadata) AS metadata
        FROM vector_results v
        FULL OUTER JOIN keyword_results k ON v.id = k.id
        WHERE COALESCE(v.vector_score, 0) * 0.7
            + COALESCE(k.keyword_score, 0) * 0.3 >= @MinSimilarity
        ORDER BY combined_score DESC
        LIMIT @TopK";

Why 0.7 / 0.3 weighting:

    Vector search gets 70% weight because semantic relevance is
    more important for natural language questions. Keyword search
    gets 30% weight to boost results with exact term matches.

    These weights are tunable. For technical documentation with
    many specific terms (error codes, API names, configuration
    keys), you might increase keyword weight to 0.4 or 0.5.

    Start with 0.7/0.3 and adjust based on retrieval quality
    evaluation.


4.5 Handling Empty Result Sets
-------------------------------

When no results meet the similarity threshold, your system must
handle this gracefully instead of sending empty context to the LLM.

    public async Task<ChatResponse> AskAsync(
        string question,
        CancellationToken cancellationToken)
    {
        var retrievalOptions = new RetrievalOptions
        {
            TopK = 5,
            MinimumSimilarity = 0.75,
            MetadataFilters = GetCurrentTenantFilters()
        };

        var documents = await _retrievalService.RetrieveAsync(
            question, retrievalOptions, cancellationToken);

        if (documents.Count == 0)
        {
            return new ChatResponse
            {
                Answer = "I don't have enough information in the "
                    + "available documents to answer this question. "
                    + "Please try rephrasing or contact support.",
                Sources = Array.Empty<string>(),
                Confidence = 0
            };
        }

        // Continue with context assembly and LLM call...
    }

Why returning early instead of asking the LLM:

    If you send an empty or near-empty context to the LLM with the
    instruction "answer based on context," one of two things
    happens:
    1. The model says "I don't have enough information" (good but
       you wasted an LLM call and its latency/cost).
    2. The model ignores the empty context and hallucinates an
       answer from training data (bad -- defeats the purpose of
       RAG).

    Short-circuiting before the LLM call saves cost, reduces
    latency, and guarantees a safe response.


4.6 Defensive Design Patterns
-------------------------------

    PATTERN 1: SIMILARITY SCORE LOGGING
    Always log similarity scores for debugging retrieval quality:

        _logger.LogInformation(
            "Retrieved {Count} documents. Scores: {Scores}",
            documents.Count,
            string.Join(", ", documents.Select(
                d => $"{d.SourceId}:{d.SimilarityScore:F3}")));

    Without this, you cannot diagnose why the system returns
    irrelevant answers. Was it a retrieval problem (low scores)?
    Or a generation problem (good documents but bad LLM output)?

    PATTERN 2: MAXIMUM CONTEXT SIZE ENFORCEMENT
    The total size of retrieved chunks must fit within the LLM's
    context window minus space for the system prompt and response:

        var maxContextTokens = _options.MaxInputTokens
            - EstimateTokenCount(systemPrompt)
            - _options.DefaultMaxTokens; // reserve for response

        var contextChunks = new List<RetrievedDocument>();
        var currentTokens = 0;

        foreach (var doc in documents.OrderByDescending(
            d => d.SimilarityScore))
        {
            var chunkTokens = EstimateTokenCount(doc.Content);
            if (currentTokens + chunkTokens > maxContextTokens)
                break;

            contextChunks.Add(doc);
            currentTokens += chunkTokens;
        }

    This prevents context window overflow. Without it, a query
    that matches many large documents would produce a prompt that
    exceeds the model's limit, causing either an error or silent
    truncation (where the model ignores the end of the prompt).

    PATTERN 3: DEDUPLICATION
    Multiple chunks from the same document might be returned.
    Decide whether to keep all of them (more context from the
    same source) or deduplicate (diverse sources):

        var deduplicated = documents
            .GroupBy(d => d.SourceId)
            .SelectMany(g => g.Take(2)) // max 2 chunks per source
            .OrderByDescending(d => d.SimilarityScore)
            .ToList();

    Why cap at 2 per source: If all 5 retrieved chunks come from
    the same document, you might miss relevant information from
    other documents. Capping per-source chunks encourages diversity
    in retrieved context.


=========================================
SECTION 4 DELIVERABLE
=========================================

At this point you have:
    - Query embedding generation using the same model as ingestion
    - Similarity search with pgvector using cosine distance
    - Metadata-based tenant filtering for security
    - Hybrid search combining vector and keyword search
    - Empty result handling with early return
    - Defensive patterns: logging, context size enforcement,
      deduplication

The ingestion and retrieval pipelines are complete. The next part
connects them through grounded generation (the full RAG pipeline)
and adds plugin/function calling capabilities.


=========================================
END OF FILE PART 2 OF 5
=========================================
Next part covers:
SECTION 5 -- Grounded Generation
SECTION 6 -- Plugin and Function Calling
=========================================
