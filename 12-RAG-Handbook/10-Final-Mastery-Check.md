# Module 10 — Final Mastery Check

> *"Knowledge that cannot be explained simply has not been truly understood."*

---

## What This Module Is

This is not a quiz. This is a **self-assessment** that mirrors the five learning goals stated at the beginning of this handbook. If you can answer each challenge below confidently, clearly, and in your own words, you have internalized the material and are ready for Week 1.

If you cannot, go back to the specific module and re-read it. There is no shame in re-reading. There is only risk in moving forward without understanding.

---

## Mastery Challenge 1: Can You Explain Embedding to a Non-Tech Friend?

### The Task

Imagine your friend who works in marketing asks you: *"I keep hearing about embeddings in AI. What actually are they?"*

Explain embeddings in 2-3 sentences using no technical jargon.

### What a Strong Explanation Sounds Like

*"An embedding is a way to turn words and sentences into a set of numbers that represent their meaning. The cool thing is that sentences with similar meanings get similar numbers. So if you ask 'How do I cancel my account?' and our system has a document about 'account cancellation process,' the numbers will be close together, and the system knows they're about the same thing — even though the words are different."*

### What You Should Cover

- Text becomes numbers
- Similar meaning = similar numbers
- This allows finding things by meaning, not just by exact word match

### Which Module to Revisit if Stuck

Module 1 (Section 4: What Embeddings Are in Plain English) and Module 3 (full deep dive).

---

## Mastery Challenge 2: Can You Explain Why Chunking Matters More Than Model Choice?

### The Task

Your tech lead at work says: *"We're getting bad answers from our RAG system. Let's upgrade from GPT-3.5 to GPT-4 — that should fix it."*

Explain why this is probably the wrong approach and what you would investigate first.

### What a Strong Explanation Sounds Like

*"Upgrading the model probably won't fix this. RAG answers are only as good as the context we provide to the model. If our chunking is bad — if chunks split mid-sentence, mix multiple topics, or are too large to match specific questions — then the vector search returns wrong or vague chunks. The model then reads wrong context and produces a wrong answer.*

*Before touching the model, I'd inspect the retrieved chunks for a failing query. Are they actually relevant? Do they contain the information needed to answer? If not, our problem is in chunking strategy or data preparation, and no model upgrade fixes that.*

*I'd look at:*
1. *Are chunks semantically coherent? (one topic per chunk)*
2. *Are chunks self-contained? (make sense in isolation)*
3. *Are chunks the right size? (not too small, not too large)*
4. *Is our similarity score high enough for the top results?*

*Fix the data, then reassess whether the model needs upgrading."*

### What You Should Cover

- Bad chunks → bad embeddings → bad retrieval → bad context → bad answers
- The model is the last step; it can only work with what it's given
- Debugging should start at the retrieval/chunking level, not the model level
- Chunking is a data engineering problem you can fix

### Which Module to Revisit if Stuck

Module 2 (Chunking Mastery) and Module 1 (Section 7: Why Model Upgrades Cannot Fix Bad Retrieval).

---

## Mastery Challenge 3: Can You Explain What the LLM Is NOT Doing?

### The Task

A junior developer on your team says: *"The AI is searching our database and finding the answers."*

Correct this misconception clearly.

### What a Strong Explanation Sounds Like

*"The AI (LLM) doesn't search anything. Our backend code does the searching. Here's what actually happens:*

1. *Our code takes the user's question and converts it to a vector (an embedding)*
2. *Our code queries PostgreSQL to find the most similar document chunks*
3. *Our code takes those chunks and builds a prompt — basically a message that says 'here is context, here is the question, answer using only the context'*
4. *Only then does the LLM receive that prompt. The LLM reads the context we provided and writes a response.*

*The LLM never connects to our database. It never runs a query. It never computes similarity. It doesn't even know our database exists. It's like a brilliant student taking an open-book exam — someone else finds the right pages and puts them on the desk. The student just reads and writes.*

*This is important because when the answers are wrong, the problem is usually in steps 1-3 (our code finding the wrong chunks), not step 4 (the AI writing badly). We should debug our retrieval first, not blame the model."*

### What You Should Cover

- The LLM does not search, retrieve, or query anything
- Your code handles all data access and retrieval
- The LLM only reads what's in the prompt
- The LLM does not verify truth
- Most quality problems are retrieval problems, not model problems

### Which Module to Revisit if Stuck

Module 6 (What LLM Is and Isn't Doing).

---

## Mastery Challenge 4: Can You Explain Metadata Filtering vs. Reranking?

### The Task

A colleague asks: *"What's the difference between metadata filtering and reranking? Aren't they both about improving search quality?"*

### What a Strong Explanation Sounds Like

*"They improve search quality at different stages and in different ways.*

*Metadata filtering happens BEFORE vector search. It narrows down which chunks are even eligible for semantic matching. For example, if a user from the HR department asks a question, I filter to only HR department chunks before doing the vector search. This ensures we don't return engineering docs that happen to be semantically similar. It's about scoping — reducing the search space to the right subset.*

*Reranking happens AFTER the initial retrieval. The vector search returns top 20 candidates based on embedding similarity. Then a reranker (a cross-encoder model) evaluates each candidate more carefully — it looks at the query and the chunk together, not as independent embeddings. It produces a more accurate relevance score, and I take the top 5 from those 20. It's about precision — making sure the final results are truly the best matches.*

*Metadata filtering is cheap (it's a SQL WHERE clause), fast, and should always be used when you have metadata. Reranking is expensive (requires a model call per candidate), adds latency, and is only worth it when precision is critical — like legal or medical applications.*

*I'd always use metadata filtering. I'd add reranking only when the use case justifies the extra cost and latency."*

### What You Should Cover

- Filtering = before search, scoping the search space
- Reranking = after search, improving precision of results
- Filtering is cheap (SQL WHERE); reranking is expensive (model call)
- Filtering is about correctness and isolation; reranking is about quality
- When to use each

### Which Module to Revisit if Stuck

Module 7 (Sections 1 and 3: Metadata Filtering and Reranking).

---

## Mastery Challenge 5: Can You Design a RAG Schema from Scratch?

### The Task

Design a PostgreSQL schema for a RAG system that supports:
- Multi-tenant document storage
- Vector search with pgvector
- Metadata filtering by department and content type
- Citation support (document name, section, page number, URL)
- Embedding model versioning
- Hybrid search (full-text + vector)

### What a Strong Answer Looks Like

```sql
CREATE EXTENSION IF NOT EXISTS vector;

CREATE TABLE documents (
    id              UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    tenant_id       UUID NOT NULL,
    name            TEXT NOT NULL,
    file_path       TEXT,
    url             TEXT,
    content_type    TEXT NOT NULL,      -- 'policy', 'faq', 'spec', 'runbook'
    department      TEXT,               -- 'hr', 'engineering', 'legal'
    uploaded_by     TEXT,
    uploaded_at     TIMESTAMPTZ NOT NULL DEFAULT now(),
    last_updated_at TIMESTAMPTZ,
    is_active       BOOLEAN NOT NULL DEFAULT true
);

CREATE TABLE chunks (
    id              UUID PRIMARY KEY DEFAULT gen_random_uuid(),
    document_id     UUID NOT NULL REFERENCES documents(id) ON DELETE CASCADE,
    tenant_id       UUID NOT NULL,
    
    -- Content
    content         TEXT NOT NULL,
    section_heading TEXT,
    page_number     INT,
    chunk_index     INT NOT NULL,
    
    -- Embeddings
    embedding       vector(1536) NOT NULL,
    embedding_model TEXT NOT NULL,
    
    -- Full-text search
    content_tsv     tsvector GENERATED ALWAYS AS (to_tsvector('english', content)) STORED,
    
    -- Metadata
    content_type    TEXT NOT NULL,
    department      TEXT,
    
    -- Timestamps
    created_at      TIMESTAMPTZ NOT NULL DEFAULT now(),
    is_active       BOOLEAN NOT NULL DEFAULT true
);

-- Metadata filtering indexes
CREATE INDEX idx_chunks_tenant ON chunks(tenant_id) WHERE is_active = true;
CREATE INDEX idx_chunks_tenant_type ON chunks(tenant_id, content_type) WHERE is_active = true;
CREATE INDEX idx_chunks_tenant_dept ON chunks(tenant_id, department) WHERE is_active = true;
CREATE INDEX idx_chunks_document ON chunks(document_id);

-- Vector search index
CREATE INDEX idx_chunks_hnsw ON chunks 
    USING hnsw (embedding vector_cosine_ops)
    WITH (m = 16, ef_construction = 200);

-- Full-text search index
CREATE INDEX idx_chunks_fts ON chunks USING GIN (content_tsv);
```

### What You Should Cover

- Two tables: documents (metadata) and chunks (searchable units)
- Tenant isolation in both tables
- Vector column with HNSW index
- tsvector column with GIN index for hybrid search
- Citation metadata (section_heading, page_number, document reference via FK)
- Embedding model tracking for versioning
- Composite indexes for common filter patterns
- Soft delete support

### Which Module to Revisit if Stuck

Module 4 (Schema Design), Module 7 (Metadata Filtering, Hybrid Search, Citations).

---

## Self-Assessment Rubric

Score yourself honestly on each challenge:

| Challenge | Score | Criteria |
|-----------|-------|----------|
| 1. Explain embedding to non-tech friend | ⬜ 1 ⬜ 2 ⬜ 3 ⬜ 4 ⬜ 5 | 5 = explained clearly without jargon |
| 2. Explain chunking > model choice | ⬜ 1 ⬜ 2 ⬜ 3 ⬜ 4 ⬜ 5 | 5 = identified failure cascade, debugging order |
| 3. Explain what LLM is NOT doing | ⬜ 1 ⬜ 2 ⬜ 3 ⬜ 4 ⬜ 5 | 5 = corrected misconception with analogy |
| 4. Explain filtering vs reranking | ⬜ 1 ⬜ 2 ⬜ 3 ⬜ 4 ⬜ 5 | 5 = explained both with when-to-use guidance |
| 5. Design RAG schema | ⬜ 1 ⬜ 2 ⬜ 3 ⬜ 4 ⬜ 5 | 5 = complete schema with all required features |

### Scoring Guide

- **25/25:** You're ready. Move to Week 1 with confidence.
- **20-24:** Strong foundation. Review the weak areas and move forward.
- **15-19:** Good start. Re-read the modules you scored lowest on.
- **Below 15:** Go through the handbook again. Focus on the analogies and mental models.

---

## What Comes After Week 0

You now have the mental models, the vocabulary, and the hands-on experience to:

1. **Design** a RAG system schema from scratch
2. **Implement** a complete ingestion and query pipeline in C#
3. **Debug** answer quality issues by tracing through the pipeline
4. **Discuss** RAG tradeoffs in interviews and design reviews
5. **Evaluate** whether a system needs vector search, hybrid search, reranking, or metadata filtering

Week 1 should focus on:
- Building a production-grade RAG service with a real API (not just a console app)
- Implementing Semantic Kernel or a similar framework (now that you understand what it automates)
- Deploying to AWS ECS or similar infrastructure
- Adding observability and monitoring
- Processing real documents from your organization

You have the foundation. Everything from here builds on what you already understand.

---

## ✅ Module 10 Complete — Week 0 Complete

> *"You started this handbook not knowing what RAG was. You now know what it is, how to build it, how to debug it, how to scale it, and how to explain it to anyone at any level. That's not just knowledge — that's engineering competence."*
