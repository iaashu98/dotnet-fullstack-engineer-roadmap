# Module 9 — Interview Readiness

> *"In interviews, the difference between junior and senior is not knowing the answer — it's knowing the tradeoffs."*

---

## How to Use This Module

This module provides the most common RAG interview questions, structured answers that demonstrate depth, and tradeoff discussions that show senior-level thinking. Each answer follows this pattern:

1. **Direct answer** — show you know the concept
2. **Why it matters** — show you understand the problem
3. **Tradeoffs** — show you think like an architect
4. **Example** — show you've built something real

---

## Common RAG Interview Questions

### Question 1: "What is RAG and why would you use it?"

**Strong answer:**

RAG — Retrieval-Augmented Generation — is an architecture pattern where you search your own data for relevant information and provide that information as context to an LLM before it generates a response.

You use RAG instead of fine-tuning because:
- **Data freshness:** Your documents change frequently. RAG accesses the latest version at query time. Fine-tuning creates a frozen snapshot.
- **Cost:** Fine-tuning a large model costs thousands of dollars and needs ML expertise. RAG uses the model as-is — you're just changing what's in the prompt.
- **Transparency:** With RAG, you can see exactly which documents the answer is based on and provide citations. With fine-tuning, the knowledge is baked into model weights — invisible and unverifiable.
- **Control:** RAG gives you architectural control over what information the model can access. You can filter by tenant, department, access level, freshness.

The tradeoff is that RAG requires building a retrieval pipeline (chunking, embedding, vector storage, search), which is engineering effort. But for most enterprise use cases — internal knowledge bases, customer support, compliance Q&A — RAG is the right architecture and fine-tuning is the wrong one.

---

### Question 2: "How do embeddings work? How is vector search different from keyword search?"

**Strong answer:**

An embedding is a fixed-length array of floating-point numbers (typically 1,536 for OpenAI's models) that represents the semantic meaning of text. The key property is that texts with similar meaning produce vectors that are close together in vector space, measured by cosine similarity.

The critical difference from keyword search:

Keyword search matches **exact terms**. If I search for "automobile" and the document says "car," keyword search fails. It's precise but brittle.

Vector search matches **meaning**. "Automobile" and "car" produce similar embedding vectors, so vector search finds the relevant document regardless of word choice. It's flexible but fuzzy.

The tradeoff is that vector search can also be *too* fuzzy. If someone searches for error code "ERR-4021," vector search might return chunks about error handling in general, not the specific error code. This is why production systems use **hybrid search** — combining vector similarity with keyword matching — to get the best of both worlds.

Architecturally, I'd use pgvector in PostgreSQL for most applications. It lets me store embeddings alongside metadata in the same database, filter with standard SQL, and avoid adding a separate vector database to my infrastructure. For scale beyond ~5 million vectors, I'd evaluate Qdrant or Pinecone.

---

### Question 3: "Why does chunking matter? What strategy would you use?"

**Strong answer:**

Chunking matters because it determines whether the retrieval step can find the right information. If you chunk poorly — splitting mid-sentence, mixing topics in one chunk, or making chunks too large — the embedding for that chunk won't match relevant queries, and the right information won't be retrieved.

The strategy depends on the document type:

- **Structured documents with headers** (policy handbooks, API docs): Section-based chunking. Use the headers as natural boundaries. Free metadata.
- **Unstructured prose** (meeting notes, transcripts): Sentence-based chunking with a max size constraint. Keeps sentences whole.
- **Long, hierarchical documents** (legal contracts, technical specs): Hierarchical chunking with parent-child relationships. Search at paragraph level, retrieve section for context.
- **Text with no structure** (OCR output, scraped web pages): Semantic chunking if the cost is justified, or sliding window as a cheaper fallback.

I never use fixed-size chunking in production because it ignores document structure and splits mid-sentence.

The key insight is that chunking quality has more impact on RAG output quality than model choice. You can use the best LLM in the world, but if your chunks are bad, the retrieval gives the LLM wrong context, and the answer is wrong. I'd spend 40% of RAG development time on chunking and data preparation.

---

### Question 4: "How would you design a RAG system for a multi-tenant application?"

**Strong answer:**

The critical requirement is **data isolation.** Tenant A must never see Tenant B's data in retrieval results. This means tenant filtering must happen BEFORE vector search, not after.

Schema design:

```sql
CREATE TABLE chunks (
    id          UUID PRIMARY KEY,
    tenant_id   UUID NOT NULL,           -- Partition key for isolation
    embedding   vector(1536) NOT NULL,
    content     TEXT NOT NULL,
    -- metadata columns...
);

CREATE INDEX idx_tenant ON chunks(tenant_id) WHERE is_active = true;
```

Every retrieval query includes `WHERE tenant_id = @tenantId` before the vector search. This is non-negotiable.

Beyond isolation, the architecture involves:

1. **Ingestion:** Async pipeline per tenant. Document upload → queue → background worker → chunk → embed → store with tenant_id.
2. **Retrieval:** Filter by tenant → vector search → optional reranking → prompt construction with citations.
3. **Embedding model:** Shared across tenants (same model, same vector space). Tenant-specific models are unnecessary and complicate serving.
4. **Cost allocation:** Track token usage per tenant for billing. Log embedding API calls and LLM calls with tenant context.

The tradeoff is whether to use a single shared table (simpler operations, partition by tenant_id) or separate tables per tenant (stronger isolation, more complex schema management). For most cases, a shared table with proper WHERE clauses is sufficient and operationally simpler.

---

### Question 5: "The RAG system gives wrong answers. How do you debug it?"

**Strong answer:**

I follow the pipeline from input to output, because RAG has a cascade structure where each stage depends on the previous one:

**Step 1: Check retrieval.** Print the retrieved chunks. Are they relevant to the question? This is the most common failure point. If the chunks are wrong, the answer will be wrong regardless of the model.

**Step 2: If retrieval is bad, check embedding similarity.** Embed the query and the expected chunk separately, compute cosine similarity. If similarity is low, the embedding model isn't capturing the semantic relationship. Consider: Is the query phrased very differently from the source? Is the chunk poorly formed?

**Step 3: If embedding similarity is fine but retrieval is bad, check the index.** Is the HNSW index built correctly? Are there metadata filters that are too restrictive, excluding the relevant chunk?

**Step 4: If retrieval is good but the answer is wrong, check the prompt.** Print the full prompt sent to the LLM. Is the context too long? Is the relevant information buried among irrelevant chunks? Is the temperature too high?

**Step 5: If the prompt looks good, check the model.** Lower temperature to 0.0-0.2 for factual tasks. Strengthen the grounding instruction. Try a more capable model (GPT-4o vs GPT-4o-mini).

In 80% of cases, the problem is in Step 1 or Step 2 — bad chunking or bad retrieval. I've almost never seen a case where upgrading the LLM fixed a retrieval problem.

---

### Question 6: "What's the difference between cosine similarity and dot product for vector search?"

**Strong answer:**

Cosine similarity measures the angle between two vectors, ignoring their magnitudes. It ranges from -1 (opposite direction) to 1 (same direction). Two vectors pointing the same way have cosine similarity 1 regardless of their lengths.

Dot product multiplies corresponding elements and sums them: `A·B = Σ(A[i]×B[i])`. It's affected by both direction AND magnitude.

For **normalized vectors** (magnitude = 1), cosine similarity equals dot product. Since most embedding APIs (OpenAI, Cohere) return normalized vectors, they produce identical rankings.

The practical difference: dot product is computationally cheaper (fewer operations). In pgvector, `<#>` (negative inner product) is faster than `<=>` (cosine distance) when vectors are pre-normalized.

I always verify that my embeddings are normalized (magnitude ≈ 1.0) and use dot product in production for the performance benefit.

---

### Question 7: "How would you handle hybrid search — combining vector and keyword search?"

**Strong answer:**

Hybrid search combines BM25/full-text search with vector similarity search. You need it when your corpus contains identifiers, exact values, or domain-specific terms that embeddings don't capture well.

In PostgreSQL, I'd use pgvector for vector search and the built-in `tsvector`/`tsquery` for full-text search, both in the same table:

```sql
ALTER TABLE chunks ADD COLUMN content_tsv tsvector 
    GENERATED ALWAYS AS (to_tsvector('english', content)) STORED;
CREATE INDEX ON chunks USING GIN (content_tsv);
```

For combining scores, I use **Reciprocal Rank Fusion (RRF)**:
1. Get top 20 from vector search
2. Get top 20 from full-text search
3. For each result, compute: `RRF_score = 1/(k + rank_vector) + 1/(k + rank_text)`, where k=60
4. Sort by combined RRF score, take top 5

RRF is model-agnostic and works well even though vector similarity scores (0-1) and BM25 scores are on completely different scales.

The tradeoff: hybrid search doubles the number of indexes and query complexity. Use it when you know users search for exact values. For pure natural language Q&A, vector search alone is sufficient.

---

### Question 8: "What is reranking and when would you use it?"

**Strong answer:**

Reranking is a second-pass scoring step where a **cross-encoder** model evaluates each (query, chunk) pair jointly to produce a more accurate relevance score.

The initial retrieval uses a bi-encoder (embedding model) where query and chunks are embedded independently. This is fast but misses fine-grained interactions between query and chunk text.

A cross-encoder processes query and chunk together through a transformer, capturing exactly how the query relates to each specific chunk. It's more accurate but much slower — O(n) forward passes where n is the number of candidates.

Architecture: Retrieve the top 20 via fast vector search, then rerank to top 5 with the cross-encoder. You get the speed of approximate search with the precision of exact scoring.

I'd use reranking when:
- Answer accuracy matters more than latency (legal, medical, financial)
- The top-5 from vector search often includes "close but not right" results
- Adding 200ms latency is acceptable

Skip reranking when:
- Sub-second latency is mandatory
- Vector search already produces consistently good top-5 results
- Cost is a primary concern

---

### Question 9: "How would you handle document updates in a RAG system?"

**Strong answer:**

When a source document is updated:

1. **Detect the change:** Document management system notifies the ingestion pipeline, or a scheduled job checks for modifications.
2. **Delete old chunks:** Remove all chunks with the updated document's `document_id`. This is a hard delete, not soft, because the old content is no longer accurate.
3. **Re-ingest:** Process the updated document through the full pipeline: parse → chunk → embed → store.
4. **Transaction:** Wrap the delete and insert in a single transaction to avoid a window where the document has zero chunks (would result in "I don't know" answers).

```sql
BEGIN;
DELETE FROM chunks WHERE document_id = @docId;
INSERT INTO chunks (...) VALUES (...);  -- New chunks
COMMIT;
```

The tradeoff is between freshness and cost. Real-time re-ingestion is fresher but costs more in embedding API calls. Batched nightly re-ingestion is cheaper but data can be stale for up to 24 hours. The right choice depends on how frequently documents change and how stale they can be.

For most enterprise applications, a 15-minute to 1-hour delay is acceptable.

---

### Question 10: "What separates junior RAG from senior RAG?"

**Strong answer:**

| Aspect | Junior RAG | Senior RAG |
|--------|-----------|------------|
| **Chunking** | Fixed-size, one strategy for all docs | Strategy per document type, inspects chunks before embedding |
| **Retrieval** | Pure vector search, no filtering | Metadata filtering before vector search, hybrid search |
| **Quality** | Trusts top-K results blindly | Applies similarity thresholds, reranks when needed |
| **Citations** | No source attribution | Every statement traced to a specific chunk with metadata |
| **Monitoring** | Monitors uptime | Monitors retrieval quality, similarity distributions, user feedback |
| **Schema** | Flat table, vector + text only | Rich metadata, tenant isolation, embedding versioning |
| **Updates** | Manual re-ingestion | Automated async pipeline with change detection |
| **Error handling** | "The AI made a mistake" | Systematic debugging from retrieval → embedding → prompt → model |

The single biggest differentiator: **senior RAG engineers understand that retrieval quality determines answer quality, and they invest accordingly** — in chunking, metadata design, and search optimization. Junior RAG engineers invest in prompt engineering and model selection, which are lower-impact levers.

---

## Whiteboard Explanation Patterns

### Pattern 1: The RAG Pipeline

Draw two boxes: "Ingestion" and "Query"

**Ingestion (offline):**
```
Document → [Chunk] → [Embed] → [Store in DB]
```

**Query (real-time):**
```
Question → [Embed] → [Search DB] → [Top K chunks] → [Build Prompt] → [LLM] → Answer
```

Emphasize: "The LLM only appears at the very end. Everything before it is our backend code."

### Pattern 2: The Failure Cascade

Draw a pipeline with arrows:
```
Bad chars → Bad embeddings → Bad retrieval → Bad context → Bad answers
```

"Quality flows downstream. No stage can fix the stage before it. This is why chunking quality matters more than model quality."

### Pattern 3: Hybrid Search Venn Diagram

Draw two overlapping circles:
- Left: "Keyword Search" — finds exact matches (error codes, IDs)
- Right: "Vector Search" — finds semantic matches (meaning, intent)
- Overlap: "Hybrid Search" — finds both

"Most production systems need both. Neither alone is sufficient."

---

## Tradeoff Discussion Framework

When asked about tradeoffs in an interview, structure your answer as:

1. **Options:** "There are two approaches: X and Y."
2. **Tradeoff axes:** "The tradeoffs are along [latency vs. accuracy], [cost vs. quality], [simplicity vs. flexibility]."
3. **Decision factors:** "I would choose X when [condition] and Y when [condition]."
4. **Default position:** "For the most common case, I'd start with X and migrate to Y if [specific trigger]."

Example: "pgvector vs. Pinecone"

1. **Options:** pgvector (vector search in PostgreSQL) or Pinecone (dedicated vector database).
2. **Tradeoffs:** pgvector is simpler (no new service), cheaper (free), and co-located with relational data. Pinecone is faster at scale, offers better tooling for vector operations, and is designed for billions of vectors.
3. **Decision factors:** I'd use pgvector for applications with fewer than 5M vectors where I already run PostgreSQL. I'd evaluate Pinecone when approaching 10M+ vectors or when sub-10ms query latency is required.
4. **Default:** Start with pgvector. The migration path to Pinecone is well-understood (same data model, different storage layer), and most applications never outgrow pgvector.

---

## ✅ Module 9 Complete

You now have:

- **10 common RAG interview questions** with detailed, structured answers
- **Tradeoff discussions** that demonstrate senior-level thinking
- **Whiteboard patterns** for explaining RAG architecture visually
- **A framework** for structuring any tradeoff discussion

Next: **Module 10 — Final Mastery Check**
