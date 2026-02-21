# Module 7 — From Junior RAG to Senior RAG

> *"A junior RAG system embeds, retrieves, generates. A senior RAG system filters, ranks, grounds, cites, and knows when its retrieval failed."*

---

## The Gap Between "It Works" and "It Works Well"

The pipeline you built in Module 5 is a working RAG system. It retrieves relevant chunks and generates grounded answers. But it has significant limitations that become visible in production:

1. It searches all chunks regardless of category or department
2. It relies entirely on semantic search, missing exact-match queries
3. It ranks only by vector similarity, with no second-pass verification
4. It doesn't tell the user *where* the answer came from with structured citations
5. It uses a one-size-fits-all chunking approach

This module teaches the five capabilities that transform a junior RAG system into a senior one: **metadata filtering, hybrid search, reranking, citation grounding, and advanced chunking revisited.**

These aren't optimizations. They are architectural capabilities that change your schema design, your query pipeline, and your retrieval quality in fundamental ways.

---

## 1. Metadata Filtering

### Why Filter BEFORE Semantic Search

Consider a multi-tenant SaaS application where each tenant has their own documents. A user from Tenant A asks: "What is our refund policy?"

Without filtering, the vector search searches **all** chunks across all tenants. It might return Tenant B's refund policy because it's semantically similar. This is a data isolation violation and a potential legal issue.

The fix is obvious once stated: **filter by metadata before performing vector search.** But the architectural implications are significant.

### The Principle: Narrow First, Then Search

```
Junior approach: Search all chunks → hope metadata in results is correct
Senior approach: Filter to eligible chunks → search within that subset
```

Filtering BEFORE vector search:
- **Reduces the search space** → faster queries
- **Eliminates irrelevant results** → higher precision
- **Enforces data isolation** → security and compliance
- **Enables business logic** → "only show policies updated in the last 6 months"

### SQL Examples

```sql
-- Filter by tenant (multi-tenant isolation)
SELECT content, document_name, section_heading,
       1 - (embedding <=> @queryEmbedding) AS similarity
FROM chunks
WHERE tenant_id = @tenantId        -- FILTER FIRST
  AND is_active = true
ORDER BY embedding <=> @queryEmbedding
LIMIT 5;

-- Filter by document type and department
SELECT content, document_name, section_heading,
       1 - (embedding <=> @queryEmbedding) AS similarity
FROM chunks
WHERE content_type = 'policy'       -- Only search policy documents
  AND department = 'hr'             -- Only HR department
  AND is_active = true
ORDER BY embedding <=> @queryEmbedding
LIMIT 5;

-- Filter by freshness
SELECT content, document_name, section_heading,
       1 - (embedding <=> @queryEmbedding) AS similarity
FROM chunks
WHERE source_updated_at > now() - interval '6 months'  -- Only recent data
  AND is_active = true
ORDER BY embedding <=> @queryEmbedding
LIMIT 5;

-- Filter by access level (RBAC-aware retrieval)
SELECT c.content, c.document_name, c.section_heading,
       1 - (c.embedding <=> @queryEmbedding) AS similarity
FROM chunks c
JOIN document_access da ON c.document_id = da.document_id
WHERE da.role = @userRole              -- Only documents the user can access
  AND c.is_active = true
ORDER BY c.embedding <=> @queryEmbedding
LIMIT 5;
```

### Schema Implications

Metadata filtering means your schema must include filterable columns from the start. Adding them later requires backfilling data across millions of rows.

Design for filtering on Day 1:

```sql
CREATE TABLE chunks (
    id              UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    embedding       vector(1536) NOT NULL,
    content         TEXT NOT NULL,
    
    -- Isolation and access control
    tenant_id       UUID NOT NULL,
    access_level    TEXT NOT NULL DEFAULT 'public',
    
    -- Content classification
    content_type    TEXT NOT NULL,        -- 'policy', 'faq', 'procedure', 'spec'
    department      TEXT,                 -- 'hr', 'engineering', 'legal'
    product_area    TEXT,                 -- 'billing', 'auth', 'integrations'
    
    -- Source tracking
    document_id     UUID NOT NULL,
    document_name   TEXT NOT NULL,
    section_heading TEXT,
    chunk_index     INT NOT NULL,
    
    -- Temporal
    source_updated_at   TIMESTAMPTZ,
    embedded_at         TIMESTAMPTZ NOT NULL DEFAULT now(),
    
    -- Model versioning  
    embedding_model     TEXT NOT NULL DEFAULT 'text-embedding-3-small',
    
    is_active           BOOLEAN NOT NULL DEFAULT true
);

-- Composite indexes for common filter patterns
CREATE INDEX idx_chunks_tenant_type ON chunks(tenant_id, content_type) WHERE is_active = true;
CREATE INDEX idx_chunks_tenant_dept ON chunks(tenant_id, department) WHERE is_active = true;
CREATE INDEX idx_chunks_freshness ON chunks(source_updated_at DESC) WHERE is_active = true;

-- HNSW index for vector search (used after metadata filtering)
CREATE INDEX idx_chunks_hnsw ON chunks 
    USING hnsw (embedding vector_cosine_ops)
    WITH (m = 16, ef_construction = 200);
```

### The Key Insight

**When you know metadata filtering is coming, you design your schema differently from the start.** You add columns before you need them. You create composite indexes for filter patterns. You model access control at the chunk level.

This is why Module 7 matters even if you're building your first RAG system. These concepts change your initial design decisions.

---

## 2. Hybrid Search

### Why Semantic Search Alone Isn't Enough

Semantic search excels at finding meaning across different words:
- "automobile" finds "car" ✅
- "reset password" finds "forgot credentials" ✅
- "refund policy" finds "money back guarantee" ✅

But semantic search struggles with:
- Exact identifiers: searching for error code `ERR-4021` may not match well
- Proper nouns: searching for "John Smith's account" may confuse with other names
- Acronyms: searching for `HIPAA` may not reliably match `Health Insurance Portability and Accountability Act`
- Numbers and codes: searching for "order #12345" won't reliably match by vector similarity

### What Hybrid Search Is

Hybrid search combines **full-text search** (keyword matching via PostgreSQL's `tsvector`/`tsquery`) with **vector search** (semantic similarity via pgvector).

```
Hybrid search = Full-text results ∪ Vector results → Combined ranking
```

### Implementing Hybrid Search in PostgreSQL

```sql
-- Add a tsvector column for full-text search
ALTER TABLE chunks ADD COLUMN content_tsv tsvector 
    GENERATED ALWAYS AS (to_tsvector('english', content)) STORED;

-- Create a GIN index for full-text search
CREATE INDEX idx_chunks_content_tsv ON chunks USING GIN (content_tsv);
```

```sql
-- Hybrid search query: combines full-text and vector scores
WITH vector_results AS (
    SELECT 
        id,
        content,
        document_name,
        section_heading,
        1 - (embedding <=> @queryEmbedding) AS vector_score,
        0.0::double precision AS text_score
    FROM chunks
    WHERE is_active = true
    ORDER BY embedding <=> @queryEmbedding
    LIMIT 20
),
text_results AS (
    SELECT 
        id,
        content,
        document_name,
        section_heading,
        0.0::double precision AS vector_score,
        ts_rank_cd(content_tsv, query) AS text_score
    FROM chunks, plainto_tsquery('english', @queryText) query
    WHERE content_tsv @@ query
      AND is_active = true
    ORDER BY text_score DESC
    LIMIT 20
),
combined AS (
    SELECT 
        COALESCE(v.id, t.id) AS id,
        COALESCE(v.content, t.content) AS content,
        COALESCE(v.document_name, t.document_name) AS document_name,
        COALESCE(v.section_heading, t.section_heading) AS section_heading,
        COALESCE(v.vector_score, 0) AS vector_score,
        COALESCE(t.text_score, 0) AS text_score,
        -- Reciprocal Rank Fusion (RRF) for combining scores
        -- RRF smooths the combination of different score scales
        (1.0 / (60 + ROW_NUMBER() OVER (ORDER BY v.vector_score DESC NULLS LAST))) +
        (1.0 / (60 + ROW_NUMBER() OVER (ORDER BY t.text_score DESC NULLS LAST))) AS rrf_score
    FROM vector_results v
    FULL OUTER JOIN text_results t ON v.id = t.id
)
SELECT id, content, document_name, section_heading, vector_score, text_score, rrf_score
FROM combined
ORDER BY rrf_score DESC
LIMIT 5;
```

### When to Use Hybrid Search

| Scenario | Pure Vector | Hybrid |
|----------|-------------|--------|
| "What is our refund policy?" | ✅ | ✅ |
| "Error code ERR-4021" | ❌ | ✅ |
| "HIPAA compliance requirements" | 🟡 | ✅ |
| "How to fix broken deployments" | ✅ | ✅ |
| "Order #12345 status" | ❌ | ✅ |
| "Best practices for caching" | ✅ | ✅ |

**Rule of thumb:** If your corpus contains identifiers, codes, acronyms, proper nouns, or exact values that users might search for, use hybrid search. For pure natural language queries, vector search alone is usually sufficient.

---

## 3. Reranking

### What Reranking Is

Reranking is a **second-pass scoring step** that re-evaluates the chunks returned by the initial retrieval (vector search / hybrid search) using a more sophisticated model.

The initial retrieval (vector search) uses **bi-encoder** models: the query and each chunk are embedded independently, and similarity is computed between the pre-computed vectors. This is fast (because chunk vectors are pre-computed) but imprecise (because the query and chunk don't "see" each other).

A **cross-encoder** reranker takes the query and a candidate chunk together, processes them jointly, and produces a relevance score. This is more accurate because the model can attend to specific interactions between the query and the chunk text. But it's much slower because it requires a fresh forward pass for every (query, chunk) pair.

```
Step 1: Retrieve 20 candidates via fast vector search (bi-encoder)
Step 2: Rerank the 20 candidates with a cross-encoder → top 5

Result: Higher precision than retrieving just 5 via vector search alone
```

### The Architecture

```
Query → Embed → Vector Search (top 20) → Reranker (top 5) → Prompt → LLM
```

You retrieve more candidates than you need (cheaply), then rerank them (expensively) to select the best ones.

### Cross-Encoder Explanation

A **bi-encoder** (what embedding models are) processes texts independently:

```
Bi-encoder:
  Embed("How do I reset my password?") → vector_q
  Embed("Click forgot password on login") → vector_chunk
  similarity = cosine(vector_q, vector_chunk) = 0.83
```

A **cross-encoder** processes texts together:

```
Cross-encoder:
  Score("How do I reset my password?", "Click forgot password on login") → 0.91
```

The cross-encoder can capture nuances like:
- "Click forgot password" directly answers "how do I reset" (action → instruction match)
- "on login" is contextually relevant to "password" (login context)

These nuances might be lost in independent embeddings.

### When Worth the Cost

Reranking adds latency (100-500ms per reranking call) and potentially cost (if using a cloud reranking API). It's worth it when:

- **Answer quality is critical:** Legal, medical, financial applications
- **Retrieval precision is more important than latency:** Back-office tools, not real-time chat
- **Your initial retrieval returns "close but not best" results:** Reranking helps differentiate between similar candidates
- **You can afford the latency:** Adding 200ms to a 1500ms pipeline is often acceptable

Not worth it when:
- **Latency is critical:** Real-time chat with sub-second requirements
- **Your retrieval is already precise:** If top-5 vector search consistently returns the right chunks
- **Cost is a concern:** Reranking is an additional API call per query

### Architectural Tradeoff

```
No reranker:    Retrieve 5, use 5                → Low latency, lower precision
With reranker:  Retrieve 20, rerank to 5         → Higher latency, higher precision
```

You can make this decision per-use-case. A customer-facing chatbot might skip reranking for speed. An internal compliance Q&A tool might always use reranking for accuracy.

---

## 4. Citation Grounding

### The Problem

Users don't trust AI answers they can't verify. A grounded RAG system doesn't just give an answer — it tells the user **exactly where that answer came from**.

```
Without citation:
  "Employees can carry over up to 5 days of PTO."
  → User: "Is this right? Where did you get this?"

With citation:
  "Employees can carry over up to 5 days of PTO. [Source: Employee Handbook > PTO Policy, updated Jan 2024]"
  → User: "I can verify this myself. I trust this system."
```

### Chunk Metadata Design for Citations

To produce citations, your chunks need enough metadata to identify their exact source:

```csharp
public sealed class CitableChunk
{
    public Guid Id { get; init; }
    public required string Content { get; init; }
    
    // Citation metadata
    public required string DocumentName { get; init; }     // "Employee Handbook v3.2"
    public string? SectionHeading { get; init; }            // "PTO Policy"
    public int? PageNumber { get; init; }                   // 47
    public string? Url { get; init; }                       // "https://wiki.company.com/hr/pto"
    public DateTimeOffset? LastUpdated { get; init; }        // 2024-01-15
    public string? Author { get; init; }                    // "HR Department"
    
    /// <summary>
    /// Generates a human-readable citation string.
    /// </summary>
    public string ToCitation()
    {
        var parts = new List<string> { DocumentName };
        
        if (SectionHeading is not null)
            parts.Add($"§ {SectionHeading}");
        if (PageNumber.HasValue)
            parts.Add($"p. {PageNumber}");
        if (LastUpdated.HasValue)
            parts.Add($"updated {LastUpdated:MMM yyyy}");
            
        return string.Join(" | ", parts);
    }
}
```

### Prompt Engineering for Citations

```csharp
string prompt = $"""
    You are a helpful assistant. Answer the question using ONLY the provided context.

    RULES:
    - Use ONLY information from the provided context.
    - After each statement that uses information from a source, cite it as [Source N].
    - If multiple sources support the same point, cite all of them: [Source 1][Source 3].
    - If the context does not contain enough information, say so.
    - NEVER invent information not found in the sources.

    CONTEXT:
    {string.Join("\n\n---\n\n", chunks.Select((c, i) => 
        $"[Source {i + 1}: {c.ToCitation()}]\n{c.Content}"))}

    QUESTION: {question}

    ANSWER (with citations):
    """;
```

### Post-Processing Citations

After the LLM generates a response with `[Source N]` markers, you can post-process to add links or metadata:

```csharp
/// <summary>
/// Replaces [Source N] markers in the LLM response with
/// rich citation information (URLs, page numbers, etc.)
/// </summary>
public static string EnrichCitations(
    string llmResponse,
    IReadOnlyList<CitableChunk> sources)
{
    for (int i = 0; i < sources.Count; i++)
    {
        string marker = $"[Source {i + 1}]";
        string enriched = sources[i].Url is not null
            ? $"[{sources[i].ToCitation()}]({sources[i].Url})"
            : $"[{sources[i].ToCitation()}]";
        
        llmResponse = llmResponse.Replace(marker, enriched);
    }
    
    return llmResponse;
}
```

### Trust-Building Systems

Citation is one component of a trust-building architecture:

| Feature | Purpose |
|---------|---------|
| **Citations** | User can verify the source |
| **Confidence scores** | System indicates retrieval quality |
| **"I don't know" responses** | System admits limitations |
| **Source freshness indicators** | User knows if data is current |
| **Feedback mechanism** | User can flag incorrect answers |
| **Retrieval transparency** | Show which chunks were used (for power users) |

Senior RAG systems don't just produce answers. They produce **verifiable, attributable answers** that build trust over time.

---

## 5. Advanced Chunking Strategies Revisited

Now that you understand retrieval, reranking, and citation, let's revisit when to apply advanced chunking.

### When Hierarchical Chunking Matters

**Use case:** A 200-page technical specification where users ask questions at different levels of specificity.

- "What does this specification cover?" → needs the document-level overview
- "What are the requirements for the authentication module?" → needs the section-level summary
- "What is the password length requirement?" → needs the specific paragraph

**Architecture:**

```sql
-- Parent chunks (section summaries)
INSERT INTO chunks (content, level, parent_id, ...) VALUES
('The authentication module handles user login, MFA, and session management...', 
 1, NULL, ...);

-- Child chunks (specific paragraphs)
INSERT INTO chunks (content, level, parent_id, ...) VALUES
('Passwords must be at least 12 characters and include uppercase, lowercase, number, and special character.',
 2, @parentId, ...);
```

**Retrieval strategy:** Search at the child level for precision. If retrieved, return both the child chunk and its parent for context.

```sql
-- Retrieve matching chunk and its parent for context
WITH matched AS (
    SELECT id, content, parent_id, section_heading,
           1 - (embedding <=> @queryEmbedding) AS similarity
    FROM chunks
    WHERE level = 2 AND is_active = true
    ORDER BY embedding <=> @queryEmbedding
    LIMIT 3
)
SELECT m.content AS chunk_content, m.section_heading, m.similarity,
       p.content AS parent_content, p.section_heading AS parent_heading
FROM matched m
LEFT JOIN chunks p ON m.parent_id = p.id;
```

### When Semantic Chunking Matters

**Use case:** Unstructured meeting transcripts or conversation logs with no headers.

A meeting transcript might flow like this:

> "...so the Q3 numbers look good. Revenue is up 15%. Moving on, we need to discuss the hiring plan for the engineering team. We're looking at 5 senior engineers and 2 staff engineers. Budget-wise, Sarah mentioned the facilities expansion..."

Three topics (Q3 revenue, hiring plan, facilities) flow into each other with no structural markers. Sentence-based chunking might split mid-topic. Section-based chunking has no sections to split on.

Semantic chunking detects the topic shifts by comparing consecutive sentence embeddings and inserts boundaries where similarity drops — exactly where topics change.

**Trade-off:** This requires embedding every sentence individually just to find chunk boundaries, which can be expensive for large corpora. But for unstructured text, it produces significantly better chunks than any structural approach.

---

## How Knowing These Early Changes Database Design Decisions

Here's the architectural meta-lesson of this module:

If you designed your RAG system in Module 5 and then tried to add these features in production, you would need:

1. **Database migrations** to add metadata columns (tenant_id, content_type, department, access_level)
2. **Backfill jobs** to populate metadata for existing chunks
3. **New indexes** for filter patterns
4. **tsvector columns** for hybrid search
5. **Parent-child relationships** for hierarchical chunking
6. **Citation metadata columns** (page_number, url, author, last_updated)

Each of these is a schema change, a data migration, and a deployment. In production with millions of rows, this is weeks of work.

**But if you design with these capabilities in mind from the start**, the schema includes these columns and indexes on Day 1. The columns may be nullable initially. The hybrid search index may not be used yet. But when you need them, they're already there.

**This is the difference between senior and junior engineering:** Senior engineers design for capabilities they know they'll need, even if they don't build them yet.

---

## ✅ Module 7 Complete

You now understand:

- **Metadata filtering** narrows the search space before vector search — design schema columns for it from Day 1
- **Hybrid search** combines keyword and semantic matching for queries with exact values, codes, and identifiers
- **Reranking** uses cross-encoders for a second-pass precision improvement at the cost of latency
- **Citation grounding** produces verifiable, attributable answers through chunk metadata and prompt engineering
- **Advanced chunking** (hierarchical, semantic) solves specific retrieval problems for specific document types
- **Knowing these concepts early changes your initial database design**, avoiding costly migrations later

Next: **Module 8 — System Design & Production Awareness**
