# Sections 3 & 4: RAG Architecture and Backend Mapping

> **Part 2 of 4** — Phase 1: Building Deep Mental Models  
> Retrieval Augmented Generation patterns mapped to backend engineering concepts

---

## Table of Contents

### Section 3 — What Is RAG Architecturally?
- [3.1 What Is Retrieval Augmented Generation?](#31-what-is-retrieval-augmented-generation)
- [3.2 Why RAG Exists](#32-why-rag-exists)
- [3.3 How RAG Fixes Hallucination](#33-how-rag-fixes-hallucination)
- [3.4 High-Level Flow of a RAG Request](#34-high-level-flow-of-a-rag-request)
- [3.5 Where Retrieval Fits](#35-where-retrieval-fits)
- [3.6 Where Generation Fits](#36-where-generation-fits)
- [3.7 Where Prompt Engineering Fits](#37-where-prompt-engineering-fits)
- [3.8 Where Vector Databases Fit](#38-where-vector-databases-fit)
- [3.9 What Happens Internally Step by Step](#39-what-happens-internally-step-by-step)

### Section 4 — Mapping AI Concepts to Backend Architecture
- [4.1 RAG Pipeline Compared to Middleware Pipeline](#41-rag-pipeline-compared-to-middleware-pipeline)
- [4.2 Embeddings Compared to Database Indexing](#42-embeddings-compared-to-database-indexing)
- [4.3 Prompt Compared to Function Parameters](#43-prompt-compared-to-function-parameters)
- [4.4 Temperature Compared to Non-Determinism in Distributed Systems](#44-temperature-compared-to-non-determinism-in-distributed-systems)
- [4.5 Vector Database Compared to Search Engine](#45-vector-database-compared-to-search-engine)
- [4.6 Inference Compared to Remote API Call](#46-inference-compared-to-remote-api-call)

---

## 3.1 What Is Retrieval Augmented Generation?

Retrieval Augmented Generation (RAG) is an architectural pattern that combines two distinct operations:

1. **RETRIEVAL:** Find relevant information from your own data sources.
2. **GENERATION:** Use an LLM to produce a natural-language answer grounded in that retrieved information.

The core idea: Instead of relying on the LLM's internal training data (which is frozen, incomplete, and potentially wrong), you inject fresh, authoritative, and domain-specific information into the LLM's context window right before it generates a response.

**Backend analogy:** RAG is architecturally equivalent to the Backend-for-Frontend (BFF) pattern. In a BFF, you sit between the client and multiple backend services. When a request comes in, you:

1. Fetch relevant data from various services.
2. Aggregate and transform that data.
3. Send a tailored response to the client.

RAG does exactly this:

1. Fetch relevant documents from a vector database.
2. Package them into a well-structured prompt.
3. Send that prompt to the LLM, which generates the response.

The LLM is just one downstream service in your pipeline, not the entire system.

---

## 3.2 Why RAG Exists

RAG exists because of four fundamental limitations of standalone LLMs:

| Limitation | Problem | RAG Fix |
|-----------|---------|---------|
| **Knowledge Cutoff** | LLMs are trained on data up to a specific date. Your latest policy document, last week's bug fix, yesterday's pricing change — none of this exists in the model's weights. | Retrieve the latest information at query time and inject it into the prompt. The model now has access to current data without retraining. |
| **No Access to Private Data** | LLMs were trained on public internet data. They know nothing about your internal wikis, proprietary databases, customer records, or business logic. | Index your private data in a vector database. Retrieve relevant private documents and include them in the prompt. |
| **Hallucination** | Without grounding data, LLMs generate plausible-sounding but potentially false information. | By providing authoritative source documents in the prompt, you constrain the LLM to generate answers based on those documents rather than its training data. This dramatically reduces hallucination. |
| **Cost of Retraining** | Fine-tuning or retraining an LLM on your specific data is extremely expensive (thousands to millions of dollars) and requires significant ML expertise. | RAG requires NO model retraining. You update your document store, re-generate embeddings for new documents, and the system immediately has access to the latest information. |

---

## 3.3 How RAG Fixes Hallucination

RAG does not eliminate hallucination entirely. It significantly reduces it through grounding.

**Without RAG:**

> **User:** "What is our refund policy?"  
> **LLM (standalone):** Generates a plausible-sounding refund policy based on patterns from its training data. The policy it generates has nothing to do with YOUR company's actual policy. The user has no way to know this is fabricated.

**With RAG:**

> **User:** "What is our refund policy?"  
> **RAG System:**
> 1. Embeds the question.
> 2. Searches the vector database of your company documents.
> 3. Retrieves your actual refund policy document.
> 4. Constructs a prompt: "Based on the following document, answer the user's question. Document: [your actual refund policy text]. Question: What is our refund policy?"
> 5. LLM generates a response that is grounded in your actual policy document.

The LLM is now synthesizing and summarizing YOUR authoritative data, not inventing answers. If it does deviate from the provided documents, you can detect this through validation layers.

> [!WARNING]
> The LLM can still hallucinate even with RAG if:
> - The retrieved documents are irrelevant (bad retrieval quality).
> - The prompt does not clearly instruct the model to only use provided context.
> - The model "ignores" parts of the context (happens with very long contexts).
> - The question is ambiguous and multiple documents conflict.
>
> This is why prompt engineering and retrieval quality are critical components of a production RAG system.

---

## 3.4 High-Level Flow of a RAG Request

Here is the complete lifecycle of a single RAG request:

### Offline Phase (Data Ingestion — happens before any queries)

1. **DOCUMENT COLLECTION** — Gather your source documents: PDFs, wiki pages, database records, API documentation, policy documents, etc.

2. **DOCUMENT CHUNKING** — Split large documents into smaller pieces (chunks). Typical chunk size: 200 to 1000 tokens. This is necessary because:
   - Embedding models have input size limits.
   - Smaller chunks produce more precise embeddings.
   - Retrieval is more targeted with smaller, focused chunks.

3. **EMBEDDING GENERATION** — Each chunk is converted to a vector using an embedding model.

4. **VECTOR STORAGE** — Each vector, along with the original chunk text and metadata (source document, page number, timestamp, etc.), is stored in a vector database.

### Online Phase (Query Processing — happens per user request)

5. **USER QUERY** — User submits a natural-language question.

6. **QUERY EMBEDDING** — The user's question is converted to a vector using the SAME embedding model that was used for documents.

7. **SIMILARITY SEARCH** — The query vector is compared against all document vectors in the vector database. The top-K most similar document chunks are returned (K is typically 3 to 10).

8. **CONTEXT ASSEMBLY** — The retrieved document chunks are assembled into a structured prompt along with system instructions and the user's original question.

9. **LLM GENERATION** — The assembled prompt is sent to the LLM. The LLM generates a response based on the provided context.

10. **RESPONSE DELIVERY** — The generated response is returned to the user, optionally with citations pointing to the source documents.

---

## 3.5 Where Retrieval Fits

Retrieval is the intelligence layer that determines WHAT information the LLM gets to see. It sits between the user's question and the LLM.

**Backend analogy:** Retrieval is like the query layer in a CQRS (Command Query Responsibility Segregation) system. It is a read-optimized path specifically designed to quickly find and return the most relevant data for a given query. Just as a CQRS read model is denormalized and indexed for fast querying, a vector database stores pre-computed embeddings for fast semantic search.

The quality of retrieval determines the quality of the entire system. If retrieval returns irrelevant documents, the LLM will either:

- Generate answers based on irrelevant context (wrong answers).
- Ignore the context and hallucinate (back to square one).
- State that it cannot find relevant information (unhelpful).

This is why retrieval engineering — choosing the right embedding model, optimizing chunk sizes, implementing hybrid search, tuning similarity thresholds — is where most of the engineering effort in a RAG system goes.

---

## 3.6 Where Generation Fits

Generation is the synthesis layer. After retrieval provides the relevant documents, the LLM's job is to:

1. Read and comprehend the retrieved documents.
2. Understand the user's question.
3. Synthesize a coherent, natural-language response that accurately answers the question based on the documents.

The LLM adds value because:

- It can summarize multiple documents into a single answer.
- It can rephrase technical documents into simpler language.
- It can combine information from multiple sources.
- It can follow specific response format instructions.

Without the LLM, you would just return raw document chunks to the user, forcing them to read through multiple documents to find their answer. The LLM is the assembly layer that produces the final, polished output.

**Backend analogy:** If retrieval is the data access layer, generation is the business logic layer that processes raw data into a meaningful response for the consumer.

---

## 3.7 Where Prompt Engineering Fits

Prompt engineering is the practice of carefully constructing the text input you send to the LLM to maximize the quality of its output.

In a RAG system, the prompt typically has three parts:

**SYSTEM INSTRUCTIONS:**
```
"You are a helpful assistant for Acme Corp. Answer questions
based ONLY on the provided context. If the context does not
contain the answer, say 'I do not have enough information.'
Do not make up answers."
```

**RETRIEVED CONTEXT:**
```
"Context documents:
[Document 1 text]
[Document 2 text]
[Document 3 text]"
```

**USER QUESTION:**
```
"User question: What is the SLA for our premium tier?"
```

**Backend analogy:** Prompt engineering is like writing the contract for a service interface. Just as you carefully define request DTOs, validation rules, and expected response formats for your APIs, you carefully define the prompt structure to control how the LLM behaves.

The prompt is your primary control mechanism over the LLM. You do not control the model's internal logic. You control what it sees and how you frame the task. This is fundamentally different from calling a deterministic API where you control the implementation.

**What breaks without good prompt engineering:**
- The LLM ignores retrieved context and uses training data.
- The LLM generates overly verbose or off-topic responses.
- The LLM does not follow output format requirements.
- The LLM hallucinates despite having correct context.

---

## 3.8 Where Vector Databases Fit

A vector database is a specialized database designed to store, index, and search high-dimensional vectors efficiently.

**Examples:** Pinecone, Weaviate, Qdrant, Milvus, PostgreSQL with pgvector extension, Amazon OpenSearch with vector search.

**Why a specialized database?** Regular databases are optimized for exact match, range queries, and sorted retrieval. Vector search requires a fundamentally different type of indexing:

```
SQL Database:    "Find all rows WHERE status = 'active'"
Vector Database: "Find the 5 vectors most similar to this
                  query vector using cosine similarity"
```

Vector databases use specialized indexing algorithms (HNSW, IVF, etc.) that enable approximate nearest neighbor search across millions of high-dimensional vectors in milliseconds. Doing this with a brute-force comparison would be O(n) per query, which is unacceptable at scale.

**Backend analogy:** A vector database is to semantic search what Elasticsearch is to full-text search. Elasticsearch builds inverted indices optimized for term matching. A vector database builds vector indices optimized for similarity matching. Both are purpose-built for a specific type of query that a general-purpose database handles poorly.

**What a vector database stores per record:**
- The embedding vector (e.g., 1536 floating-point numbers).
- The original text chunk (or a reference to it).
- Metadata (source document, timestamp, category, etc.).

Metadata enables filtered search: "Find the 5 most similar vectors, but only from documents tagged as 'engineering' that were updated in the last 30 days." This is equivalent to combining semantic search with traditional WHERE clause filtering.

---

## 3.9 What Happens Internally Step by Step

Let us trace a single request through a production RAG system with precise detail:

1. User types: **"What are the memory limits for our t3.large EC2 instances?"**

2. The application receives this as a string via an API endpoint.

3. The string is sent to the **EMBEDDING MODEL API** (e.g., Amazon Titan Embeddings via Bedrock). The API returns a vector of 1024 floating-point numbers.

4. That vector is sent to the **VECTOR DATABASE** with the query: "Return the top 5 nearest neighbors." The vector database uses its HNSW index to find the 5 document chunk vectors most similar to the query vector. Each result includes the original text and a similarity score.

5. Results are returned:

| Chunk | Similarity | Content |
|-------|-----------|---------|
| A | 0.94 | Text about EC2 instance types and their specs |
| B | 0.91 | Text about memory allocation policies |
| C | 0.87 | Text about t3 instance family details |
| D | 0.72 | Text about general AWS pricing |
| E | 0.65 | Text about S3 storage limits |

6. A similarity threshold filter removes Chunk D and E because 0.72 and 0.65 are below the configured threshold of 0.80.

7. Chunks A, B, and C are assembled into a prompt:

```
System: You are a technical assistant. Answer based ONLY on
the provided context.

Context:
[Text of Chunk A]
[Text of Chunk B]
[Text of Chunk C]

Question: What are the memory limits for our t3.large EC2
instances?
```

8. This prompt is sent to the **LLM API** (e.g., Claude via Bedrock). The LLM processes the prompt and generates a response token by token.

9. The response streams back: "Based on the documentation, t3.large EC2 instances have 8 GiB of memory..."

10. The application returns the response to the user, along with source citations pointing to the original documents.

**Performance profile:**
- Total latency: Typically 2–8 seconds for the entire flow
- Total API calls: 2 (one to embedding model, one to LLM)
- Vector database query: sub-millisecond to low milliseconds

---

## 4.1 RAG Pipeline Compared to Middleware Pipeline

In ASP.NET Core, the middleware pipeline processes an HTTP request through a chain of components: authentication, routing, rate limiting, response compression, and so on. Each component reads the request, optionally modifies it, and passes it along.

A RAG pipeline works identically:

```
ASP.NET Core Middleware Pipeline:
    Request → Auth → Routing → Controller → Response

RAG Pipeline:
    User Query → Query Preprocessing → Embedding →
    Retrieval → Context Assembly → Prompt Construction →
    LLM Inference → Response Post-processing → Response
```

Each stage in the RAG pipeline is a discrete, testable component:

| RAG Stage | Backend Equivalent | Purpose |
|-----------|-------------------|---------|
| **Query Preprocessing** | Request validation and normalization middleware | Clean the query (remove noise, expand abbreviations, detect language, classify intent) |
| **Embedding** | Serialization middleware | Convert query from text format to vector format |
| **Retrieval** | Data access layer called by the controller | Fetch relevant data from the vector store |
| **Context Assembly** | Response model mapper or DTO assembler | Structure raw retrieved data into LLM-expected format |
| **Prompt Construction** | Building the request to a downstream service | Combine system instructions, context, and query into structured input |
| **LLM Inference** | Calling a downstream microservice via HTTP | Send assembled prompt and receive generated text |
| **Response Post-processing** | Response transformation middleware | Clean, validate, format, and filter LLM output |

This mental model is powerful because it means you can apply everything you know about middleware design — separation of concerns, dependency injection, logging, error handling, retry policies — directly to a RAG pipeline.

---

## 4.2 Embeddings Compared to Database Indexing

In a relational database, you create indices to enable fast lookups. Without an index, every query requires a full table scan.

Embeddings serve the same purpose for semantic search:

| Aspect | Database Index | Embedding + Vector Index |
|--------|---------------|------------------------|
| **Purpose** | Pre-compute a data structure for fast exact/range lookups | Pre-compute a data structure for fast similarity lookups |
| **When Created** | During data ingestion (`CREATE INDEX`) | During data ingestion (generate embedding, insert into vector DB) |
| **What It Stores** | Sorted references keyed by column values | High-dimensional vectors with pointers to original data |
| **Query Type** | `WHERE column = value`, `WHERE column BETWEEN x AND y` | "Find the K vectors most similar to this query vector" |

The parallel extends to maintenance:

- When you update a row in a database, its indices are updated. When you update a document in a RAG system, its embedding must be regenerated and the vector database updated.
- When you add a new database column, you might need a new index. When you add a new type of content, you might need to adjust your chunking strategy or embedding model.

**What would break without this analogy being understood:** Engineers who do not think of embeddings as indices often fail to plan for embedding regeneration when documents change, leading to stale search results — the vector-database equivalent of index rot.

---

## 4.3 Prompt Compared to Function Parameters

When you call a function or API endpoint, you pass parameters that control its behavior:

```csharp
await _orderService.CreateOrder(
    customerId: 12345,
    items: cartItems,
    shippingMethod: "express",
    discountCode: "SAVE20"
);
```

Each parameter influences the function's output. The function's behavior is deterministic given the same parameters.

A prompt is the "parameter set" for an LLM:

| Prompt Component | Equivalent | Role |
|-----------------|-----------|------|
| System instruction | Configuration | Controls behavior |
| Context documents | Function arguments | Provides data |
| User question | Method name | Specifies the task |
| Output format instruction | Return type | Shapes the response |

### Key Differences

**Function parameters** are typed, validated, and bounded. The function either uses them correctly or throws an exception.

**Prompt parameters** are untyped, unvalidated, and unbounded. The LLM may follow your instructions, partially follow them, or ignore them entirely. There is no compiler or type system enforcing compliance.

This is why prompt engineering is partly art, partly engineering. You must:
- Be explicit (the model does not infer unstated requirements).
- Be structured (clear separation of sections reduces ambiguity).
- Test empirically (you cannot predict behavior from the prompt alone).

**What would break without this understanding:** Engineers who treat prompts like typed API contracts are surprised when the LLM returns JSON with wrong field names, ignores length limits, or includes extra text. Prompts are influence, not control.

---

## 4.4 Temperature Compared to Non-Determinism in Distributed Systems

Temperature is a parameter (0.0 to 2.0, typically) that controls how random the LLM's token selection is:

| Temperature | Behavior | Character |
|-------------|---------|-----------|
| **0.0** | Always selects most probable token. Nearly deterministic. | Predictable but potentially repetitive |
| **0.5** | Moderate randomness. Usually high-probability tokens. | Good balance of creativity and reliability |
| **1.0** | Standard randomness. More diverse outputs. | Higher risk of unexpected responses |
| **1.5+** | High randomness. Increasingly unpredictable. | Creative but potentially incoherent |

**Backend analogy: Temperature is like the consistency model in a distributed database:**

- **Temperature 0.0 = STRONG CONSISTENCY** — You always get the most "agreed upon" answer. Predictable. Reliable. But potentially missing nuance.
- **Temperature 0.5 = BOUNDED STALENESS** — You get reasonably consistent results with some variation. Good for most workloads.
- **Temperature 1.0+ = EVENTUAL CONSISTENCY** — You might get different results depending on the replica you hit. More variation, less predictability.

For RAG systems, temperature should almost always be **LOW (0.0 to 0.3)**. You want the model to faithfully synthesize information from the retrieved documents, not creatively riff on them. High temperature in a RAG system leads to the model embellishing or reinterpreting the source material.

**What would break without understanding temperature:** Engineers who leave temperature at default (often 1.0) and wonder why their RAG system gives different answers to the same question, or why the model sometimes "makes up" additional details not present in the retrieved context.

---

## 4.5 Vector Database Compared to Search Engine

A vector database serves a role similar to Elasticsearch or Apache Solr in a traditional architecture, but with a fundamentally different indexing and query paradigm.

| Aspect | Elasticsearch | Vector Database | Hybrid Search |
|--------|--------------|-----------------|--------------|
| **Index Type** | Inverted index (maps terms to documents) | Vector index (maps points in high-dimensional space) | Both |
| **Query** | Full-text search with BM25 scoring | Nearest-neighbor search with cosine similarity | Combined ranking |
| **Strength** | Finding documents containing specific terms | Finding documents with similar meaning regardless of terms | Comprehensive coverage |
| **Weakness** | Cannot understand meaning or synonyms natively | Cannot do exact term matching natively | Increased complexity |

**Hybrid Search (Production Best Practice):** Many production RAG systems combine both approaches:

1. Vector search for semantic relevance.
2. Keyword search for exact term matching.
3. A fusion algorithm that combines both ranked lists.

This is like having both a full-text index and a B-tree index on the same table — each optimized for different query patterns, used together for comprehensive coverage.

---

## 4.6 Inference Compared to Remote API Call

Inference is the process of sending input to a trained model and receiving output. In a cloud-based LLM setup (which is what you will use with AWS Bedrock), inference is literally a remote API call.

```csharp
// YOUR MICROSERVICE CALLING ANOTHER MICROSERVICE:
var response = await _httpClient.PostAsync(
    "https://orders-api/v1/orders",
    orderPayload
);

// YOUR APPLICATION CALLING AN LLM:
var response = await _bedrockClient.InvokeModelAsync(
    modelId: "anthropic.claude-3-sonnet",
    payload: promptPayload
);
```

Both are network calls to a remote service. Both involve:

| Concern | Details |
|---------|---------|
| **Latency** | Network round trip + processing time. LLM inference is typically 2–30 seconds — orders of magnitude slower than a typical microservice call. |
| **Failure Modes** | Timeouts, rate limiting (HTTP 429), service unavailability, malformed responses. All the same failure modes you handle with Polly retry policies, circuit breakers, and fallback strategies apply. |
| **Cost** | Billed per token. A single request might cost $0.001 to $0.10 depending on model and prompt size. Multiply by thousands of requests/day and cost management becomes architectural. |
| **Rate Limits** | Providers enforce tokens-per-minute and requests-per-minute limits. Same queuing and throttling strategies as third-party API integrations. |
| **Idempotency** | LLM calls are NOT idempotent (unless temperature is 0.0). Same request can produce different responses. Caching strategy must account for this. |

**What would break without this understanding:** Engineers who treat LLM inference as a local function call instead of a remote API call fail to implement timeout handling, retry logic, cost monitoring, and rate limit management — leading to production outages and unexpected bills.

---

*End of Part 2 — RAG Architecture & Backend Mapping*  
*Continues in Part 3: Semantic Kernel, Bedrock & End-to-End Mental Model*
