# Module 3 — Embeddings Deep Dive (Mathematics Without Fear)

> *"An embedding is to meaning what GPS coordinates are to location — a numerical representation that lets computers calculate the 'distance' between ideas."*

---

## Why This Module Matters

In Module 1, we said embeddings are "numerical representations of meaning." In Module 2, we said chunking quality determines retrieval quality. But neither module explained what actually happens when text becomes numbers — or what those numbers mean.

This module bridges that gap. You will:

1. Understand what a vector actually is, in terms you use daily as a backend engineer
2. Understand what "embedding space" means and why it matters
3. Know precisely what embeddings are NOT (to avoid bad architectural decisions)
4. Build a minimal C# console app that calls an embedding API, receives a real vector, and inspects it

By the end of this module, vectors will feel as concrete to you as database rows.

---

## 1. What Is a Vector?

### You Already Use Vectors

As a .NET developer, you work with arrays all the time:

```csharp
int[] scores = [98, 75, 82, 91, 88];
double[] temperatures = [72.5, 68.3, 71.2, 69.8];
```

A **vector** is an ordered list of numbers. That's it. Mathematically, a vector in ℝⁿ is a point in n-dimensional space, where n is the number of elements.

- `[3, 4]` is a 2D vector — a point on a flat plane
- `[3, 4, 5]` is a 3D vector — a point in 3D space
- `[0.023, -0.156, 0.891, ..., 0.442]` (1,536 numbers) is a 1,536-dimensional vector — a point in 1,536-dimensional space

You can't visualize 1,536 dimensions. Nobody can. But the math works exactly the same as in 2D or 3D. You can measure the distance between two points, find the angle between two points relative to the origin, and determine which points are "close" to each other.

### The Key Property: Position Encodes Information

In a regular array, the position of an element is just an index. `scores[0]` means "the first score." The position doesn't carry semantic meaning — you could reorder the array and still have valid scores.

In an embedding vector, **the position of each number matters**. Each dimension (each index in the vector) represents some abstract feature of the text. You, as a developer, don't choose what these features are — the embedding model learned them during its training.

Roughly (and this is a simplification, but it's directionally correct):

- Dimension 47 might loosely encode something about "formality vs. informality"
- Dimension 312 might loosely encode something about "technical vs. non-technical"
- Dimension 891 might loosely encode something about "positive vs. negative sentiment"

No individual dimension has a clean, human-readable meaning. The meaning emerges from the **entire pattern of numbers across all 1,536 dimensions**.

This is important: **you never need to interpret individual dimensions.** You only need to compare entire vectors to other entire vectors. The comparison tells you how similar two pieces of text are in meaning.

---

## 2. What Is Embedding Space?

### The Cartesian Grid Analogy

You know Cartesian coordinates. A 2D grid with an x-axis and y-axis. Every point on the grid has coordinates (x, y).

If you plotted cities by (latitude, longitude), nearby cities would cluster together:

```
New York   (40.71, -74.01)
Newark     (40.74, -74.17)   ← close to New York
Tokyo      (35.68, 139.65)   ← far from both
```

**Embedding space is the same concept, but in 1,536 dimensions, and the axes represent features of meaning instead of geography.**

When you embed the text `"How do I reset my password?"`, the embedding model maps it to a specific point in this 1,536-dimensional space. When you embed `"I forgot my login credentials"`, it maps to a nearby point. When you embed `"What are your business hours?"`, it maps to a distant point.

### What "Close" Means

Two vectors are "close" in embedding space if they have similar values across all dimensions. This closeness is measured using mathematical distance/similarity functions:

**Cosine Similarity** (most common for text embeddings):

Measures the angle between two vectors. If two vectors point in the same direction (regardless of length), their cosine similarity is 1. If they point in opposite directions, it's -1. If they're perpendicular (unrelated), it's 0.

```
cosine_similarity(A, B) = (A · B) / (||A|| × ||B||)

where:
  A · B      = sum of (A[i] × B[i]) for all i   (dot product)
  ||A||      = square root of sum of (A[i]²)     (magnitude/length)
```

For normalized vectors (vectors where ||A|| = 1), cosine similarity simplifies to just the dot product.

**In plain terms:** Cosine similarity tells you how similar two texts are in meaning, on a scale from -1 (opposite meaning) to 1 (same meaning). In practice, most text embeddings fall in the range 0.0 to 1.0, where:

- 0.90+ → Very similar (likely about the same topic)
- 0.75–0.90 → Related (similar domain or topic)
- 0.50–0.75 → Loosely related
- Below 0.50 → Probably unrelated

These ranges are approximate and vary by embedding model.

### Why This Math Matters to Backend Engineers

You don't need to implement cosine similarity from scratch — pgvector does it for you. But understanding it helps you:

1. **Choose the right similarity operator** in your SQL queries (cosine vs. dot product vs. L2 distance)
2. **Understand why normalization matters** (pre-normalized vectors make cosine similarity cheaper)
3. **Tune retrieval thresholds** (what similarity score counts as "relevant enough?")
4. **Debug retrieval problems** (why did this chunk score 0.82 when you expected 0.95?)

---

## 3. Why Similar Meaning → Close Vectors

### How Embedding Models Learn

Embedding models are trained on massive text corpora with a specific objective: **texts that appear in similar contexts should produce similar vectors.**

During training, the model sees billions of examples like:

- "The **car** drove down the highway" and "The **automobile** drove down the highway" appear in similar contexts → their embeddings should be similar
- "The **car** drove down the highway" and "The **symphony** played at the concert hall" appear in different contexts → their embeddings should be different

Over billions of training examples, the model learns a mapping from text to vector space where semantic similarity is preserved as geometric proximity.

### What "Similarity" Captures

Embedding similarity captures multiple dimensions of meaning simultaneously:

| Similarity Type | Example |
|----------------|---------|
| Synonyms | "car" ≈ "automobile" |
| Paraphrases | "How do I cancel?" ≈ "What's the cancellation process?" |
| Topic | "PostgreSQL indexing" ≈ "database query performance" |
| Intent | "I want a refund" ≈ "Give me my money back" |
| Domain | "myocardial infarction" ≈ "heart attack" |

This is far more powerful than keyword matching. A keyword search for "automobile" would miss documents containing only "car." An embedding search for "automobile" would find "car" documents because their vectors are close.

### What "Similarity" Does NOT Capture

Embeddings have real limitations:

**Negation:** "I love this product" and "I don't love this product" may produce similar embeddings because they share most of the same words and context. The negation changes the meaning dramatically, but the embedding difference may be subtle.

**Exact values:** "The price is $99" and "The price is $999" may produce similar embeddings. The embedding captures "this is about price" but doesn't precisely encode the numerical value.

**Temporal relationships:** "Event A happened before Event B" and "Event B happened before Event A" may produce similar embeddings. The order of events is a detail that embeddings may not fully capture.

**These limitations are why you need metadata filtering and hybrid search (Module 7). Embeddings are powerful for semantic similarity, but they are not a complete solution for all retrieval needs.**

---

## 4. Why Embeddings Are NOT Keywords

This distinction is critical and frequently misunderstood.

### Keyword matching is exact and brittle

```sql
-- Traditional keyword search
SELECT * FROM documents 
WHERE content LIKE '%automobile%';

-- Misses: "car", "vehicle", "sedan", "SUV", "driving"
-- All of these are semantically relevant but keyword-invisible
```

### Embedding matching is fuzzy and flexible

```sql
-- Vector similarity search (pgvector)
SELECT * FROM documents 
ORDER BY embedding <=> query_embedding  -- cosine distance
LIMIT 5;

-- Finds: "car", "vehicle", "sedan" — anything semantically close
-- regardless of exact word overlap
```

### The Architecture Implication

If you treat embeddings as "fuzzy keyword matching," you'll make bad design decisions. Embeddings capture **meaning**, not **words**. This means:

- A document about "containerization" will be similar to a query about "Docker" even if it never mentions "Docker" by name
- A document about "HTTP 503 errors" will be similar to a query about "service unavailable" even without exact word overlap
- A document about "cost reduction" will be similar to a query about "saving money" even with zero shared words

This also means embeddings can match things you **don't** want matched. A document about "Python snakes in the Amazon rainforest" might match a query about "Python AWS Lambda deployment" because both contain "Python" and "Amazon." This is where metadata filtering becomes important (Module 7).

---

## 5. Why Embeddings Are NOT Summaries

A summary is a human-readable condensation of text. You can read a summary and understand what the original text was about.

An embedding is a machine-readable representation. You look at `[0.023, -0.156, 0.891, ...]` and see nothing meaningful. You cannot reverse-engineer the original text from its embedding.

**Embeddings are one-way transformations.** Text → Vector is well-defined. Vector → Text does not exist as a function. You cannot "decode" an embedding back into text.

This has architectural implications:

1. **You must store the original text alongside the embedding.** The embedding is only useful for search. To display content to the user or to send context to the LLM, you need the original text.

2. **If the source text changes, you must re-embed.** You can't "update" an embedding. You generate a new one from the updated text.

3. **Embeddings from different models are incompatible.** An embedding from OpenAI's `text-embedding-3-small` (1,536 dimensions) and an embedding from Cohere's `embed-english-v3` (1,024 dimensions) are not comparable. They exist in different spaces with different dimensional meanings. You cannot mix them in the same vector store.

---

## 6. Why Embeddings Are Static Numeric Representations

An embedding for a piece of text does not change over time. Is does not adapt to the user asking the question. It does not change based on the day of the week.

```csharp
// This always produces the same vector for the same text and model
var embedding1 = await GetEmbedding("What is the refund policy?");
var embedding2 = await GetEmbedding("What is the refund policy?");
// embedding1 == embedding2 (within floating point precision)
```

This has practical implications:

- **Embeddings can be computed once and cached.** You don't need to re-embed your document chunks every time someone asks a question. You embed them once during ingestion and store the vectors in your database.
- **Only the user's query is embedded in real-time.** The latency of a single embedding call is typically 50-200ms. This is the only embedding call in the query pipeline.
- **Re-embedding is needed only when source content changes** or when you switch embedding models.

---

## 7. Why Embeddings Alone Are Not Intelligence

An embedding model does not "understand" text. It does not reason about text. It maps text to a point in vector space based on patterns learned during training. 

The embedding model cannot:

- Determine if a statement is true or false
- Reason about contradictions between two texts
- Infer new information not present in the text
- Understand temporal relationships
- Perform arithmetic or logical deduction

The embedding model is a **specialist in semantic mapping**. It does one thing superbly well: converting text into a numerical representation where meaning is preserved as geometric proximity. It has no other capabilities.

In the RAG pipeline:
- The **embedding model** handles the "semantic search" step — finding chunks similar to the query
- The **LLM** handles the "reading and writing" step — understanding the retrieved context and generating a response
- **Your backend code** handles everything else — chunking, storage, retrieval, prompt construction, response parsing

---

## C# Implementation: Calling an Embedding API

Let's build a minimal console app that embeds a sentence, receives a vector, and inspects it. We'll support both OpenAI and Ollama (for local, free embeddings).

### Project Setup

```bash
dotnet new console -n RagHandbook.Embeddings
cd RagHandbook.Embeddings
dotnet add package System.Net.Http.Json
```

### Option A: Using OpenAI Embedding API

```csharp
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RagHandbook.Embeddings;

/// <summary>
/// Calls the OpenAI embedding API to convert text into a vector.
/// This is the most common embedding provider for production RAG systems.
/// 
/// Prerequisites:
/// - OpenAI API key (set as environment variable OPENAI_API_KEY)
/// - Internet access
/// 
/// Cost: ~$0.00002 per 1K tokens for text-embedding-3-small
/// </summary>
public sealed class OpenAiEmbeddingService : IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly string _model;

    private const string BaseUrl = "https://api.openai.com/v1/embeddings";

    public OpenAiEmbeddingService(string apiKey, string model = "text-embedding-3-small")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(apiKey);

        _model = model;
        _httpClient = new HttpClient();
        _httpClient.DefaultRequestHeaders.Add("Authorization", $"Bearer {apiKey}");
    }

    /// <summary>
    /// Embeds a single piece of text and returns the vector.
    /// </summary>
    public async Task<float[]> EmbedAsync(string text, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        var request = new EmbeddingRequest
        {
            Input = text,
            Model = _model
        };

        var response = await _httpClient.PostAsJsonAsync(BaseUrl, request, ct);
        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<EmbeddingResponse>(ct)
            ?? throw new InvalidOperationException("Failed to parse embedding response.");

        return result.Data[0].Embedding;
    }

    /// <summary>
    /// Embeds multiple texts in a single API call (batch embedding).
    /// More efficient than calling EmbedAsync in a loop.
    /// </summary>
    public async Task<float[][]> EmbedBatchAsync(
        IReadOnlyList<string> texts, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(texts);
        if (texts.Count == 0)
            throw new ArgumentException("At least one text is required.", nameof(texts));

        var request = new EmbeddingBatchRequest
        {
            Input = texts.ToArray(),
            Model = _model
        };

        var response = await _httpClient.PostAsJsonAsync(BaseUrl, request, ct);
        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<EmbeddingResponse>(ct)
            ?? throw new InvalidOperationException("Failed to parse embedding response.");

        // Sort by index to ensure order matches input
        return result.Data
            .OrderBy(d => d.Index)
            .Select(d => d.Embedding)
            .ToArray();
    }

    public void Dispose() => _httpClient.Dispose();
}

// --- Request/Response DTOs ---

file sealed class EmbeddingRequest
{
    [JsonPropertyName("input")]
    public required string Input { get; init; }

    [JsonPropertyName("model")]
    public required string Model { get; init; }
}

file sealed class EmbeddingBatchRequest
{
    [JsonPropertyName("input")]
    public required string[] Input { get; init; }

    [JsonPropertyName("model")]
    public required string Model { get; init; }
}

file sealed class EmbeddingResponse
{
    [JsonPropertyName("data")]
    public required EmbeddingData[] Data { get; init; }

    [JsonPropertyName("usage")]
    public required UsageData Usage { get; init; }
}

file sealed class EmbeddingData
{
    [JsonPropertyName("embedding")]
    public required float[] Embedding { get; init; }

    [JsonPropertyName("index")]
    public int Index { get; init; }
}

file sealed class UsageData
{
    [JsonPropertyName("prompt_tokens")]
    public int PromptTokens { get; init; }

    [JsonPropertyName("total_tokens")]
    public int TotalTokens { get; init; }
}
```

### Option B: Using Ollama (Free, Local Embeddings)

```csharp
using System.Net.Http.Json;
using System.Text.Json.Serialization;

namespace RagHandbook.Embeddings;

/// <summary>
/// Calls Ollama's local embedding API. No API key needed. Runs on your machine.
/// 
/// Prerequisites:
/// - Ollama installed (https://ollama.ai)
/// - An embedding model pulled: ollama pull nomic-embed-text
/// - Ollama running: ollama serve
/// 
/// Cost: Free (runs locally on your hardware)
/// </summary>
public sealed class OllamaEmbeddingService : IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly string _model;

    public OllamaEmbeddingService(
        string model = "nomic-embed-text",
        string baseUrl = "http://localhost:11434")
    {
        _model = model;
        _httpClient = new HttpClient { BaseAddress = new Uri(baseUrl) };
    }

    /// <summary>
    /// Embeds a single piece of text and returns the vector.
    /// </summary>
    public async Task<float[]> EmbedAsync(string text, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        var request = new OllamaEmbeddingRequest
        {
            Model = _model,
            Prompt = text
        };

        var response = await _httpClient.PostAsJsonAsync("/api/embeddings", request, ct);
        response.EnsureSuccessStatusCode();

        var result = await response.Content.ReadFromJsonAsync<OllamaEmbeddingResponse>(ct)
            ?? throw new InvalidOperationException("Failed to parse Ollama embedding response.");

        // Ollama returns double[], we convert to float[] for consistency with OpenAI
        return result.Embedding.Select(d => (float)d).ToArray();
    }

    public void Dispose() => _httpClient.Dispose();
}

file sealed class OllamaEmbeddingRequest
{
    [JsonPropertyName("model")]
    public required string Model { get; init; }

    [JsonPropertyName("prompt")]
    public required string Prompt { get; init; }
}

file sealed class OllamaEmbeddingResponse
{
    [JsonPropertyName("embedding")]
    public required double[] Embedding { get; init; }
}
```

### The Main Program: Embed, Inspect, Compare

```csharp
using RagHandbook.Embeddings;

namespace RagHandbook.Embeddings;

/// <summary>
/// Demonstrates embedding text, inspecting vectors, and comparing similarity.
/// 
/// This program shows you exactly what an embedding looks like and how
/// similar texts produce similar vectors.
/// </summary>
public static class Program
{
    public static async Task Main(string[] args)
    {
        // Choose your embedding provider:
        // Option A: OpenAI (requires API key)
        var apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
        
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            Console.WriteLine("OPENAI_API_KEY environment variable not set.");
            Console.WriteLine("Set it with: export OPENAI_API_KEY=your_key_here");
            Console.WriteLine("Or use Ollama by uncommenting the Ollama section.");
            return;
        }

        using var embeddingService = new OpenAiEmbeddingService(apiKey);

        // Option B: Ollama (free, local)
        // using var embeddingService = new OllamaEmbeddingService();

        Console.WriteLine("=== Embedding Deep Dive ===\n");

        // --- Step 1: Embed a single sentence ---
        string sentence = "How do I reset my password?";
        Console.WriteLine($"Input text: \"{sentence}\"");
        Console.WriteLine("Calling embedding API...\n");

        float[] vector = await embeddingService.EmbedAsync(sentence);

        Console.WriteLine($"Vector received!");
        Console.WriteLine($"  Dimensions: {vector.Length}");
        Console.WriteLine($"  First 10 values: [{string.Join(", ", vector.Take(10).Select(v => v.ToString("F6")))}]");
        Console.WriteLine($"  Last 5 values:   [{string.Join(", ", vector.TakeLast(5).Select(v => v.ToString("F6")))}]");
        Console.WriteLine($"  Min value:        {vector.Min():F6}");
        Console.WriteLine($"  Max value:        {vector.Max():F6}");
        Console.WriteLine($"  Mean value:       {vector.Average():F6}");
        
        // Calculate magnitude (L2 norm) to check if already normalized
        double magnitude = Math.Sqrt(vector.Sum(v => (double)v * v));
        Console.WriteLine($"  Magnitude (L2):   {magnitude:F6}");
        Console.WriteLine($"  Is normalized:    {Math.Abs(magnitude - 1.0) < 0.01}");
        Console.WriteLine();

        // --- Step 2: Compare similar sentences ---
        Console.WriteLine("=== Comparing Similar Sentences ===\n");

        string[] sentences =
        [
            "How do I reset my password?",              // Original
            "I forgot my login credentials",             // Similar meaning
            "What is the password reset process?",       // Very similar
            "The weather is nice today",                 // Completely different
            "PostgreSQL connection pooling strategies"   // Different domain
        ];

        // Embed all sentences
        float[][] embeddings = new float[sentences.Length][];
        for (int i = 0; i < sentences.Length; i++)
        {
            embeddings[i] = await embeddingService.EmbedAsync(sentences[i]);
        }

        // Compare each sentence to the first one
        Console.WriteLine($"Reference: \"{sentences[0]}\"\n");

        for (int i = 1; i < sentences.Length; i++)
        {
            double similarity = CosineSimilarity(embeddings[0], embeddings[i]);
            string label = similarity switch
            {
                >= 0.90 => "VERY SIMILAR",
                >= 0.75 => "RELATED",
                >= 0.50 => "LOOSELY RELATED",
                _ => "UNRELATED"
            };

            Console.WriteLine($"  vs \"{sentences[i]}\"");
            Console.WriteLine($"     Cosine similarity: {similarity:F4} [{label}]");
            Console.WriteLine();
        }

        // --- Step 3: Demonstrate that the same text always produces the same vector ---
        Console.WriteLine("=== Determinism Check ===\n");
        
        float[] vector1 = await embeddingService.EmbedAsync("Hello world");
        float[] vector2 = await embeddingService.EmbedAsync("Hello world");
        
        bool identical = vector1.Zip(vector2, (a, b) => Math.Abs(a - b) < 1e-6).All(x => x);
        Console.WriteLine($"Same text, two calls, identical vectors: {identical}");
    }

    /// <summary>
    /// Calculates cosine similarity between two vectors.
    /// Returns a value between -1 (opposite) and 1 (identical).
    /// </summary>
    private static double CosineSimilarity(float[] a, float[] b)
    {
        if (a.Length != b.Length)
            throw new ArgumentException("Vectors must have the same dimensionality.");

        double dotProduct = 0;
        double magnitudeA = 0;
        double magnitudeB = 0;

        for (int i = 0; i < a.Length; i++)
        {
            dotProduct += a[i] * (double)b[i];
            magnitudeA += a[i] * (double)a[i];
            magnitudeB += b[i] * (double)b[i];
        }

        magnitudeA = Math.Sqrt(magnitudeA);
        magnitudeB = Math.Sqrt(magnitudeB);

        if (magnitudeA == 0 || magnitudeB == 0)
            return 0;

        return dotProduct / (magnitudeA * magnitudeB);
    }
}
```

### Expected Output (Approximate)

```
=== Embedding Deep Dive ===

Input text: "How do I reset my password?"
Calling embedding API...

Vector received!
  Dimensions: 1536
  First 10 values: [0.012345, -0.023456, 0.045678, ..., 0.034567]
  Last 5 values:   [0.001234, -0.005678, 0.009012, -0.003456, 0.007890]
  Min value:        -0.123456
  Max value:         0.134567
  Mean value:        0.000123
  Magnitude (L2):    1.000012
  Is normalized:     True

=== Comparing Similar Sentences ===

Reference: "How do I reset my password?"

  vs "I forgot my login credentials"
     Cosine similarity: 0.8634 [RELATED]

  vs "What is the password reset process?"
     Cosine similarity: 0.9251 [VERY SIMILAR]

  vs "The weather is nice today"
     Cosine similarity: 0.3812 [UNRELATED]

  vs "PostgreSQL connection pooling strategies"
     Cosine similarity: 0.2947 [UNRELATED]

=== Determinism Check ===

Same text, two calls, identical vectors: True
```

---

## What That Vector Represents — In Real Terms

Let's take a moment to process what just happened.

You sent the string `"How do I reset my password?"` to an API. You received back 1,536 floating-point numbers.

Those 1,536 numbers collectively encode:

- **The intent** — this is a question, specifically a "how-to" question
- **The domain** — this is about account management / authentication
- **The action** — resetting something
- **The object** — a password
- **The tone** — neutral, direct, seeking help
- **The level** — end-user level, not developer-level

No single number encodes any of these. The **pattern across all 1,536 numbers together** creates a representation where texts with similar intents, domains, actions, objects, tones, and levels have similar patterns.

When you search your vector database with this embedding, you're asking: "Find me the chunks in my knowledge base that are most similar to this pattern." The database returns chunks about password resets, login procedures, and account recovery — not because it matched the word "password," but because the semantic pattern is closest.

---

## Key Takeaways

1. **A vector is an ordered list of numbers** — you already work with arrays, this is the same thing in a different context.

2. **Embedding space is a coordinate system for meaning** — similar meanings are close together, different meanings are far apart.

3. **Cosine similarity measures semantic closeness** — it's the "distance metric" for meaning. Values near 1 mean similar; values near 0 mean unrelated.

4. **Embeddings are NOT keywords, NOT summaries, NOT dynamic** — they are static, one-way, numerical representations of meaning.

5. **You must store original text alongside embeddings** — embeddings are for search, original text is for display and context.

6. **Same model, same text → same vector** — embeddings are deterministic and cacheable.

7. **Different models produce incompatible embeddings** — never mix embedding models in the same vector store.

8. **The embedding API call is the only "AI" step in the search pipeline** — everything else (storage, retrieval, comparison) is database engineering.

---

## ✅ Module 3 Complete

You now understand:

- What vectors are and how they work as representations of meaning
- What embedding space means geometrically
- How cosine similarity measures semantic closeness
- What embeddings are NOT (and why each distinction matters architecturally)
- How to call an embedding API from C# and inspect the result
- What the returned vector actually represents

Next: **Module 4 — Storing and Retrieving with PostgreSQL (pgvector)**
