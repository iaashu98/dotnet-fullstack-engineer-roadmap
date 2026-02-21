# Module 4 — Storing and Retrieving with PostgreSQL (pgvector)

> *"A vector database is not magic. It is a table with a funny column type, an index for fast similarity search, and an operator that computes distance instead of equality."*

---

## Why PostgreSQL with pgvector?

As a .NET backend engineer, you already operate PostgreSQL in production. You know its transaction model, its indexing strategies, its backup procedures, its connection pooling. You have Npgsql in your project. You have migration scripts. You have monitoring.

**pgvector** is a PostgreSQL extension that adds three things:

1. A `vector` column type that stores fixed-length arrays of floats
2. Distance operators for similarity comparison (`<=>` for cosine, `<#>` for negative inner product, `<->` for L2)
3. Index types for fast approximate nearest neighbor search (IVFFlat, HNSW)

That's it. No new database to learn. No new ORM. No new deployment pipeline. You add an extension to a database you already run, and suddenly it can do vector search.

### When to Use pgvector vs. Dedicated Vector Databases

| Factor | pgvector | Pinecone / Weaviate / Qdrant |
|--------|----------|-------------------------------|
| **Setup complexity** | Add extension to existing DB | New service to deploy and manage |
| **Operational overhead** | None (it's PostgreSQL) | Another database in your infrastructure |
| **Transactional consistency** | Full ACID with your relational data | Eventual consistency, separate system |
| **SQL filtering** | Native WHERE clauses with vector search | Custom filter syntax, varies by vendor |
| **Scale limit** | ~5-10 million vectors comfortably | Designed for billions |
| **Cost** | Free (open source) | Paid SaaS or self-hosted |
| **Performance at scale** | Good enough for 95% of applications | Optimized for massive scale |

**The rule of thumb:** Start with pgvector. If you hit its limits (which most applications never do), migrate to a dedicated vector database. You'll have the same data model either way.

---

## 1. What pgvector Is — Technically

### The Extension

pgvector is a C extension for PostgreSQL. It is not a fork or a separate product. It runs inside your PostgreSQL process, uses PostgreSQL's buffer pool and WAL, and is backed up with your regular `pg_dump`.

### Installing pgvector

```sql
-- In PostgreSQL (requires pgvector installed on the server)
CREATE EXTENSION IF NOT EXISTS vector;
```

On managed PostgreSQL services:
- **AWS RDS for PostgreSQL**: pgvector is available as a supported extension (enable via parameter group or `CREATE EXTENSION`)
- **Azure Database for PostgreSQL**: Supported as a pre-installed extension
- **Google Cloud SQL for PostgreSQL**: Supported
- **Docker (for local development)**:

```dockerfile
FROM pgvector/pgvector:pg16
```

Or with Docker Compose:

```yaml
services:
  postgres:
    image: pgvector/pgvector:pg16
    environment:
      POSTGRES_DB: raghandbook
      POSTGRES_USER: rag
      POSTGRES_PASSWORD: rag_password
    ports:
      - "5432:5432"
    volumes:
      - pgdata:/var/lib/postgresql/data

volumes:
  pgdata:
```

---

## 2. Cosine Similarity — Intuitive Explanation

You already saw the formula in Module 3. Let's build deeper intuition.

### The Angle Between Two Arrows

Imagine two arrows starting from the same point (the origin). If both arrows point in exactly the same direction, the angle between them is 0°, and the cosine of 0° is 1. They are maximally similar.

If both arrows point in opposite directions, the angle is 180°, and the cosine of 180° is -1. They are maximally dissimilar.

If one arrow points north and the other points east, the angle is 90°, and the cosine of 90° is 0. They are completely unrelated.

**Cosine similarity ignores the length of the arrows.** A short arrow pointing north and a long arrow pointing north are still maximally similar (cosine = 1). This is why cosine similarity is preferred for text embeddings — we care about the direction (meaning) not the magnitude (which can vary based on text length).

### In pgvector

```sql
-- Cosine distance (1 - cosine similarity)
-- Lower values = more similar (0 = identical, 2 = opposite)
SELECT embedding <=> query_embedding AS cosine_distance
FROM chunks
ORDER BY cosine_distance
LIMIT 5;
```

Note: pgvector uses **cosine distance** (1 - similarity), not similarity directly. So **lower values are better.** This is a common source of confusion. `<=>` measures distance, not similarity.

---

## 3. Dot Product — Intuitive Explanation

The dot product (inner product) of two vectors is:

```
A · B = A[0]×B[0] + A[1]×B[1] + ... + A[n]×B[n]
```

For **normalized vectors** (vectors where the magnitude is 1), the dot product equals the cosine similarity. Since most embedding APIs return normalized vectors, dot product and cosine similarity produce identical rankings.

### Why Use Dot Product Instead of Cosine?

**Performance.** Dot product requires fewer operations than cosine similarity (no need to compute magnitudes). If your vectors are already normalized (OpenAI's embeddings are), dot product is computationally cheaper and produces the same ranking.

### In pgvector

```sql
-- Negative inner product (pgvector convention: lower = more similar)
-- Uses <#> operator
SELECT embedding <#> query_embedding AS neg_inner_product
FROM chunks
ORDER BY neg_inner_product
LIMIT 5;
```

pgvector uses **negative** inner product so that lower values are better (consistent with `<=>` and `<->`).

---

## 4. Why Normalization Matters

### What Normalization Is

A normalized vector has a magnitude (L2 norm) of exactly 1. Visually, it sits on the surface of a unit hypersphere.

To normalize a vector:

```
normalized[i] = vector[i] / magnitude

where: magnitude = sqrt(vector[0]² + vector[1]² + ... + vector[n]²)
```

### Why It Matters

1. **Cosine similarity = dot product for normalized vectors.** This means you can use the faster dot product operator (`<#>`) and get the same results as cosine distance (`<=>`).

2. **OpenAI's embeddings are already normalized.** If you're using `text-embedding-3-small` or `text-embedding-3-large`, the returned vectors have magnitude ~1.0. You don't need to normalize them.

3. **Some models are NOT pre-normalized.** If you use a model that returns unnormalized vectors, you must normalize before storing OR use cosine distance (which normalizes implicitly).

4. **Mixing normalized and unnormalized vectors breaks everything.** If half your vectors are normalized and half aren't, distance calculations are meaningless.

### Best Practice

Always check:

```csharp
double magnitude = Math.Sqrt(vector.Sum(v => (double)v * v));
bool isNormalized = Math.Abs(magnitude - 1.0) < 0.01;
```

If not normalized, normalize before storing:

```csharp
float[] Normalize(float[] vector)
{
    double magnitude = Math.Sqrt(vector.Sum(v => (double)v * v));
    if (magnitude == 0) return vector;
    return vector.Select(v => (float)(v / magnitude)).ToArray();
}
```

---

## 5. SQL Schema Design

### The Core Table

```sql
-- Enable pgvector
CREATE EXTENSION IF NOT EXISTS vector;

-- The chunks table: your primary vector store
CREATE TABLE chunks (
    -- Primary key
    id              UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    
    -- The embedding vector (1536 dimensions for OpenAI text-embedding-3-small)
    embedding       vector(1536) NOT NULL,
    
    -- The original text content (for display and LLM context)
    content         TEXT NOT NULL,
    
    -- Source document tracking (for citation and traceability)
    document_id     UUID NOT NULL,
    document_name   TEXT NOT NULL,
    
    -- Chunk ordering within the document
    chunk_index     INT NOT NULL,
    
    -- Section metadata (for filtering and context)
    section_heading TEXT,
    
    -- Content classification (for metadata filtering)
    content_type    TEXT,           -- 'policy', 'faq', 'procedure', 'specification', etc.
    department      TEXT,           -- 'hr', 'engineering', 'legal', 'finance', etc.
    
    -- Temporal metadata
    source_updated_at   TIMESTAMPTZ,  -- When the source document was last updated
    embedded_at         TIMESTAMPTZ NOT NULL DEFAULT now(),
    
    -- Embedding model tracking (critical for re-embedding)
    embedding_model     TEXT NOT NULL DEFAULT 'text-embedding-3-small',
    embedding_version   INT NOT NULL DEFAULT 1,
    
    -- Soft delete support
    is_active           BOOLEAN NOT NULL DEFAULT true,
    
    -- Timestamps
    created_at          TIMESTAMPTZ NOT NULL DEFAULT now(),
    updated_at          TIMESTAMPTZ NOT NULL DEFAULT now()
);

-- Comments for documentation
COMMENT ON TABLE chunks IS 'Stores text chunks with their vector embeddings for RAG retrieval';
COMMENT ON COLUMN chunks.embedding IS 'Vector embedding from the embedding model, used for similarity search';
COMMENT ON COLUMN chunks.content IS 'Original text content, sent to the LLM as context';
COMMENT ON COLUMN chunks.embedding_model IS 'The model and version used to generate this embedding';
```

### Why These Columns?

| Column | Purpose |
|--------|---------|
| `id` | Unique identity for each chunk |
| `embedding` | The vector for similarity search |
| `content` | The original text — what the LLM actually reads |
| `document_id` | Groups chunks by source document |
| `document_name` | Human-readable source reference for citations |
| `chunk_index` | Maintains chunk order for context reconstruction |
| `section_heading` | Enables filtering by section before vector search |
| `content_type` | Enables filtering by document type |
| `department` | Enables organizational filtering |
| `source_updated_at` | Tracks data freshness |
| `embedded_at` | Tracks when embedding was generated |
| `embedding_model` | Critical for re-embedding when changing models |
| `embedding_version` | Supports versioned embeddings |
| `is_active` | Soft delete without losing data |

### Indexes

```sql
-- Standard B-tree indexes for metadata filtering
CREATE INDEX idx_chunks_document_id ON chunks(document_id);
CREATE INDEX idx_chunks_content_type ON chunks(content_type);
CREATE INDEX idx_chunks_department ON chunks(department);
CREATE INDEX idx_chunks_embedding_model ON chunks(embedding_model);
CREATE INDEX idx_chunks_is_active ON chunks(is_active) WHERE is_active = true;

-- Composite index for common filter combinations
CREATE INDEX idx_chunks_type_dept ON chunks(content_type, department) 
    WHERE is_active = true;

-- ===================================================
-- VECTOR INDEXES (choose one based on your needs)
-- ===================================================

-- Option A: HNSW Index (recommended for most use cases)
-- Pros: Faster queries, better recall at same speed
-- Cons: Slower to build, more memory
CREATE INDEX idx_chunks_embedding_hnsw ON chunks 
    USING hnsw (embedding vector_cosine_ops)
    WITH (m = 16, ef_construction = 200);

-- Option B: IVFFlat Index (simpler, less memory)
-- Pros: Faster to build, less memory
-- Cons: Lower recall, needs retraining after significant inserts
-- Note: Requires data in the table first (needs to compute centroids)
-- CREATE INDEX idx_chunks_embedding_ivfflat ON chunks 
--     USING ivfflat (embedding vector_cosine_ops)
--     WITH (lists = 100);
```

### HNSW vs. IVFFlat: Which Index?

| Factor | HNSW | IVFFlat |
|--------|------|---------|
| **Query speed** | Faster (for same recall) | Slower |
| **Recall** | Higher (fewer missed results) | Lower |
| **Build time** | Slower | Faster |
| **Memory** | More | Less |
| **Insert performance** | Better (no retraining needed) | Must rebuild after significant inserts |
| **Tuning** | `m` and `ef_construction` | `lists` and `probes` |
| **Best for** | Production systems, <5M vectors | Quick prototyping, very large datasets |

**Recommendation:** Use HNSW unless you have a specific reason not to. It's more forgiving and produces better results with less tuning.

---

## 6. Core SQL Operations

### Insert a Chunk with Embedding

```sql
INSERT INTO chunks (
    id, embedding, content, document_id, document_name,
    chunk_index, section_heading, content_type, department,
    source_updated_at, embedding_model
) VALUES (
    gen_random_uuid(),
    '[0.023, -0.156, 0.891, ...]'::vector,  -- The embedding vector
    'Full-time employees are eligible for medical, dental, and vision insurance. Coverage begins on the first day of the month following 30 days of continuous employment.',
    '550e8400-e29b-41d4-a716-446655440000',
    'employee_handbook.pdf',
    0,
    'Medical Insurance',
    'policy',
    'hr',
    '2024-01-15T00:00:00Z',
    'text-embedding-3-small'
);
```

### Top-K Similarity Search (Basic)

```sql
-- Find the 5 most similar chunks to a query embedding
SELECT 
    id,
    content,
    document_name,
    section_heading,
    1 - (embedding <=> $1::vector) AS similarity  -- Convert distance to similarity
FROM chunks
WHERE is_active = true
ORDER BY embedding <=> $1::vector  -- $1 is the query embedding
LIMIT 5;
```

### Top-K with Metadata Filtering

```sql
-- Find similar HR policy chunks only
SELECT 
    id,
    content,
    document_name,
    section_heading,
    1 - (embedding <=> $1::vector) AS similarity
FROM chunks
WHERE is_active = true
  AND content_type = 'policy'
  AND department = 'hr'
ORDER BY embedding <=> $1::vector
LIMIT 5;
```

### Top-K with Similarity Threshold

```sql
-- Only return chunks above a minimum similarity threshold
SELECT 
    id,
    content,
    document_name,
    section_heading,
    1 - (embedding <=> $1::vector) AS similarity
FROM chunks
WHERE is_active = true
  AND (1 - (embedding <=> $1::vector)) > 0.70  -- Minimum similarity
ORDER BY embedding <=> $1::vector
LIMIT 5;
```

### Retrieve Adjacent Chunks (For Context Expansion)

```sql
-- After finding a matching chunk, get its surrounding chunks for context
WITH matched_chunk AS (
    SELECT document_id, chunk_index
    FROM chunks
    WHERE id = $1  -- The matched chunk's ID
)
SELECT 
    c.id,
    c.content,
    c.chunk_index,
    c.section_heading
FROM chunks c
JOIN matched_chunk mc ON c.document_id = mc.document_id
WHERE c.chunk_index BETWEEN mc.chunk_index - 1 AND mc.chunk_index + 1
  AND c.is_active = true
ORDER BY c.chunk_index;
```

---

## 7. C# Implementation with Npgsql

### NuGet Packages

```bash
dotnet add package Npgsql
dotnet add package Pgvector              # pgvector support for Npgsql
dotnet add package Pgvector.Npgsql       # Npgsql plugin for pgvector
```

### Connection Setup

```csharp
using Npgsql;
using Pgvector;
using Pgvector.Npgsql;

namespace RagHandbook.Storage;

/// <summary>
/// Manages PostgreSQL connections with pgvector support.
/// In production, use connection pooling (NpgsqlDataSource).
/// </summary>
public sealed class VectorDbConnection
{
    private readonly NpgsqlDataSource _dataSource;

    public VectorDbConnection(string connectionString)
    {
        var dataSourceBuilder = new NpgsqlDataSourceBuilder(connectionString);
        dataSourceBuilder.UseVector(); // Register pgvector type handlers
        _dataSource = dataSourceBuilder.Build();
    }

    public NpgsqlConnection GetConnection() => _dataSource.CreateConnection();
    
    /// <summary>
    /// Opens a connection asynchronously. 
    /// Use within a 'using' block or 'await using' statement.
    /// </summary>
    public async Task<NpgsqlConnection> OpenConnectionAsync(CancellationToken ct = default)
    {
        var conn = _dataSource.CreateConnection();
        await conn.OpenAsync(ct);
        return conn;
    }
}
```

### Storing Chunks with Embeddings

```csharp
using Npgsql;
using NpgsqlTypes;
using Pgvector;

namespace RagHandbook.Storage;

/// <summary>
/// Repository for storing and retrieving text chunks with embeddings.
/// Uses raw Npgsql for clarity — no ORM magic between you and the database.
/// </summary>
public sealed class ChunkRepository
{
    private readonly VectorDbConnection _db;

    public ChunkRepository(VectorDbConnection db)
    {
        _db = db;
    }

    /// <summary>
    /// Stores a single chunk with its embedding vector.
    /// </summary>
    public async Task InsertChunkAsync(
        Guid id,
        float[] embedding,
        string content,
        Guid documentId,
        string documentName,
        int chunkIndex,
        string? sectionHeading = null,
        string? contentType = null,
        string? department = null,
        string embeddingModel = "text-embedding-3-small",
        CancellationToken ct = default)
    {
        const string sql = """
            INSERT INTO chunks (
                id, embedding, content, document_id, document_name,
                chunk_index, section_heading, content_type, department,
                embedding_model
            ) VALUES (
                @id, @embedding, @content, @documentId, @documentName,
                @chunkIndex, @sectionHeading, @contentType, @department,
                @embeddingModel
            )
            """;

        await using var conn = await _db.OpenConnectionAsync(ct);
        await using var cmd = new NpgsqlCommand(sql, conn);

        cmd.Parameters.AddWithValue("id", id);
        cmd.Parameters.AddWithValue("embedding", new Vector(embedding));
        cmd.Parameters.AddWithValue("content", content);
        cmd.Parameters.AddWithValue("documentId", documentId);
        cmd.Parameters.AddWithValue("documentName", documentName);
        cmd.Parameters.AddWithValue("chunkIndex", chunkIndex);
        cmd.Parameters.AddWithValue("sectionHeading", 
            (object?)sectionHeading ?? DBNull.Value);
        cmd.Parameters.AddWithValue("contentType", 
            (object?)contentType ?? DBNull.Value);
        cmd.Parameters.AddWithValue("department", 
            (object?)department ?? DBNull.Value);
        cmd.Parameters.AddWithValue("embeddingModel", embeddingModel);

        await cmd.ExecuteNonQueryAsync(ct);
    }

    /// <summary>
    /// Batch inserts multiple chunks. 
    /// Uses a transaction for atomicity and binary COPY for performance.
    /// </summary>
    public async Task InsertChunksBatchAsync(
        IReadOnlyList<ChunkRecord> chunks,
        CancellationToken ct = default)
    {
        await using var conn = await _db.OpenConnectionAsync(ct);
        await using var transaction = await conn.BeginTransactionAsync(ct);

        try
        {
            foreach (var chunk in chunks)
            {
                const string sql = """
                    INSERT INTO chunks (
                        id, embedding, content, document_id, document_name,
                        chunk_index, section_heading, content_type, department,
                        embedding_model
                    ) VALUES (
                        @id, @embedding, @content, @documentId, @documentName,
                        @chunkIndex, @sectionHeading, @contentType, @department,
                        @embeddingModel
                    )
                    """;

                await using var cmd = new NpgsqlCommand(sql, conn, transaction);
                cmd.Parameters.AddWithValue("id", chunk.Id);
                cmd.Parameters.AddWithValue("embedding", new Vector(chunk.Embedding));
                cmd.Parameters.AddWithValue("content", chunk.Content);
                cmd.Parameters.AddWithValue("documentId", chunk.DocumentId);
                cmd.Parameters.AddWithValue("documentName", chunk.DocumentName);
                cmd.Parameters.AddWithValue("chunkIndex", chunk.ChunkIndex);
                cmd.Parameters.AddWithValue("sectionHeading",
                    (object?)chunk.SectionHeading ?? DBNull.Value);
                cmd.Parameters.AddWithValue("contentType",
                    (object?)chunk.ContentType ?? DBNull.Value);
                cmd.Parameters.AddWithValue("department",
                    (object?)chunk.Department ?? DBNull.Value);
                cmd.Parameters.AddWithValue("embeddingModel", chunk.EmbeddingModel);

                await cmd.ExecuteNonQueryAsync(ct);
            }

            await transaction.CommitAsync(ct);
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
    }

    /// <summary>
    /// Performs a similarity search against the vector store.
    /// Returns the top K most similar chunks to the query embedding.
    /// </summary>
    public async Task<IReadOnlyList<RetrievedChunk>> SearchSimilarAsync(
        float[] queryEmbedding,
        int topK = 5,
        double minSimilarity = 0.0,
        string? contentTypeFilter = null,
        string? departmentFilter = null,
        CancellationToken ct = default)
    {
        // Build the query dynamically based on filters
        var conditions = new List<string> { "is_active = true" };
        var parameters = new List<NpgsqlParameter>
        {
            new("queryEmbedding", new Vector(queryEmbedding))
        };

        if (contentTypeFilter is not null)
        {
            conditions.Add("content_type = @contentType");
            parameters.Add(new NpgsqlParameter("contentType", contentTypeFilter));
        }

        if (departmentFilter is not null)
        {
            conditions.Add("department = @department");
            parameters.Add(new NpgsqlParameter("department", departmentFilter));
        }

        if (minSimilarity > 0)
        {
            conditions.Add("(1 - (embedding <=> @queryEmbedding)) > @minSimilarity");
            parameters.Add(new NpgsqlParameter("minSimilarity", minSimilarity));
        }

        string whereClause = string.Join(" AND ", conditions);

        string sql = $"""
            SELECT 
                id,
                content,
                document_id,
                document_name,
                chunk_index,
                section_heading,
                content_type,
                department,
                1 - (embedding <=> @queryEmbedding) AS similarity
            FROM chunks
            WHERE {whereClause}
            ORDER BY embedding <=> @queryEmbedding
            LIMIT @topK
            """;

        await using var conn = await _db.OpenConnectionAsync(ct);
        await using var cmd = new NpgsqlCommand(sql, conn);

        foreach (var param in parameters)
            cmd.Parameters.Add(param);
        cmd.Parameters.AddWithValue("topK", topK);

        var results = new List<RetrievedChunk>();

        await using var reader = await cmd.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            results.Add(new RetrievedChunk
            {
                Id = reader.GetGuid(0),
                Content = reader.GetString(1),
                DocumentId = reader.GetGuid(2),
                DocumentName = reader.GetString(3),
                ChunkIndex = reader.GetInt32(4),
                SectionHeading = reader.IsDBNull(5) ? null : reader.GetString(5),
                ContentType = reader.IsDBNull(6) ? null : reader.GetString(6),
                Department = reader.IsDBNull(7) ? null : reader.GetString(7),
                Similarity = reader.GetDouble(8)
            });
        }

        return results;
    }
}

/// <summary>
/// Record for batch insertion.
/// </summary>
public sealed class ChunkRecord
{
    public required Guid Id { get; init; }
    public required float[] Embedding { get; init; }
    public required string Content { get; init; }
    public required Guid DocumentId { get; init; }
    public required string DocumentName { get; init; }
    public required int ChunkIndex { get; init; }
    public string? SectionHeading { get; init; }
    public string? ContentType { get; init; }
    public string? Department { get; init; }
    public string EmbeddingModel { get; init; } = "text-embedding-3-small";
}

/// <summary>
/// Represents a chunk retrieved from similarity search, with its similarity score.
/// </summary>
public sealed class RetrievedChunk
{
    public Guid Id { get; init; }
    public required string Content { get; init; }
    public Guid DocumentId { get; init; }
    public required string DocumentName { get; init; }
    public int ChunkIndex { get; init; }
    public string? SectionHeading { get; init; }
    public string? ContentType { get; init; }
    public string? Department { get; init; }
    
    /// <summary>
    /// Cosine similarity score (0 to 1). Higher = more similar.
    /// </summary>
    public double Similarity { get; init; }

    public override string ToString()
        => $"[{Similarity:F4}] {DocumentName}" +
           $"{(SectionHeading is not null ? $" > {SectionHeading}" : "")}" +
           $" (chunk {ChunkIndex})";
}
```

---

## 8. What Happens Mathematically During Retrieval

Let's trace through exactly what PostgreSQL does when you execute a similarity search.

### Step 1: Your Query Arrives

```sql
SELECT content, 1 - (embedding <=> @queryEmbedding) AS similarity
FROM chunks
WHERE is_active = true
ORDER BY embedding <=> @queryEmbedding
LIMIT 5;
```

### Step 2: Index Lookup (Approximate Nearest Neighbor)

PostgreSQL doesn't compare your query vector to every row in the table. That would be O(n), which is too slow for large tables.

Instead, the HNSW index provides a **graph-based search** that finds approximate nearest neighbors in O(log n) time:

1. Start at a random entry point in the graph
2. Move to the neighbor most similar to the query
3. Repeat until no neighbor is more similar than the current node
4. Collect the top K nodes found

This is *approximate* — it might miss the absolute best match, but it's 95-99% accurate while being orders of magnitude faster than brute force.

### Step 3: Distance Computation

For each candidate chunk, pgvector computes the cosine distance:

```
cosine_distance = 1 - cosine_similarity

cosine_similarity = (chunk · query) / (||chunk|| × ||query||)

where:
  chunk · query  = sum of (chunk[i] × query[i]) for i = 0..1535
  ||chunk||      = sqrt(sum of chunk[i]² for i = 0..1535)
  ||query||      = sqrt(sum of query[i]² for i = 0..1535)
```

For normalized vectors (magnitude = 1), this simplifies to:

```
cosine_distance = 1 - (chunk · query)
                = 1 - sum of (chunk[i] × query[i]) for i = 0..1535
```

This is 1,536 multiplications and 1,535 additions per comparison. For the final K candidates (not the entire table), this is fast.

### Step 4: Ranking and Return

PostgreSQL sorts the top K candidates by cosine distance (ascending = most similar first) and returns them with the computed similarity score.

The result: 5 text chunks, each with a similarity score, ordered from most to least relevant to the query. These chunks become the context sent to the LLM.

---

## ✅ Module 4 Complete

You now understand:

- **pgvector** is a PostgreSQL extension, not a separate database
- **Cosine similarity** measures the angle between vectors (direction = meaning)
- **Dot product** equals cosine similarity for normalized vectors (faster)
- **Normalization** ensures consistent distance calculations
- **Schema design** includes the vector column alongside rich metadata
- **HNSW indexes** enable fast approximate nearest neighbor search
- **Npgsql with Pgvector** provides native C# access to vector operations
- **The mathematical process** from query to ranked results

Next: **Module 5 — Full Manual RAG Loop (No Frameworks)**
