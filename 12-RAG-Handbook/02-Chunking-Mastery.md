# Module 2 — Chunking Mastery (The Most Underrated Skill in RAG)

> *"Bad chunking is the silent killer of RAG systems. Everything downstream — embeddings, retrieval, answers — is bounded by how well you split your source data."*

---

## Why This Entire Module Exists

Most RAG tutorials spend 5 minutes on chunking: "Split your text every 500 characters." Then they spend 3 hours on prompt engineering and LLM fine-tuning.

This is backwards.

In production, **chunking quality determines whether the right information can even be found by the vector search**. If the right information can't be found, everything else is irrelevant — your expensive model, your clever prompts, your beautiful UI.

This module covers six chunking strategies in depth, with when to use each, when not to use each, the tradeoffs of each, and C# implementations. By the end, you will be able to look at any source document — a policy handbook, API documentation, server logs, database records — and choose the right chunking strategy for the job.

---

## Why Bad Chunking Breaks Everything Downstream

Let's be precise about the failure cascade.

### Failure Mode 1: Context Destruction

Imagine this passage from a benefits document:

> *"Full-time employees are eligible for medical, dental, and vision insurance. Coverage begins on the first day of the month following 30 days of continuous employment. Part-time employees working more than 20 hours per week are eligible for dental coverage only."*

If you chunk this at a fixed 100-character boundary, you might get:

```
Chunk 1: "Full-time employees are eligible for medical, dental, and vision insurance. Coverage begins on th"
Chunk 2: "e first day of the month following 30 days of continuous employment. Part-time employees working m"
Chunk 3: "ore than 20 hours per week are eligible for dental coverage only."
```

Chunk 2 starts with "e first day" — which means nothing in isolation. If a user asks "When does coverage start?", the embedding for Chunk 2 might not match the question well because the chunk begins with a sentence fragment that breaks the semantic meaning.

**The information existed in the source document, but the chunking destroyed its retrievability.**

### Failure Mode 2: Topic Contamination

Consider a chunk that contains the end of Section A (about refund policies) and the beginning of Section B (about shipping policies):

```
Chunk: "...refund will be processed within 5-7 business days to the original payment method. 
Shipping Policy: All orders over $50 qualify for free standard shipping. Express shipping is available..."
```

The embedding for this chunk will represent a blend of "refunds" and "shipping." It won't be a strong match for either topic. A user asking about refunds will get a chunk that's only half relevant, and the shipping content becomes noise that the LLM may confuse with the actual refund details.

**The chunk contains relevant information, but it's diluted by irrelevant information from a different topic.**

### Failure Mode 3: Insufficient Context

A chunk that is too small may be technically accurate but lack the context needed for a meaningful answer:

```
Chunk: "5-7 business days"
```

What takes 5-7 business days? A refund? Shipping? Account activation? Password reset? The chunk contains a fact, but without context, neither the embedding model nor the LLM can determine what it refers to.

**The chunk is too small to carry meaning on its own.**

### The Core Principle

A good chunk is:

1. **Semantically coherent** — it covers one topic or concept
2. **Self-contained enough** — it makes sense when read in isolation
3. **Small enough** — it can be matched precisely to a specific question
4. **Large enough** — it provides sufficient context for the LLM to generate a useful answer

Finding this balance is what chunking mastery is about.

---

## Strategy 1: Fixed-Size Chunking

### What It Is

The simplest possible approach: split the text into chunks of a fixed number of characters or tokens.

```
Document: 10,000 characters
Chunk size: 500 characters
Result: 20 chunks, each exactly 500 characters (last chunk may be shorter)
```

### When to Use

- **Initial prototyping.** When you're building a proof of concept and need chunks fast.
- **Uniform, unstructured text.** Long, flowing text without clear section boundaries (e.g., transcripts of phone calls, raw text logs).
- **When you have no metadata about document structure.** If you receive plain text with no headers, no paragraphs, no formatting — fixed chunking is at least consistent.

### When NOT to Use

- **Documents with clear structure.** If your document has headers, sections, and paragraphs, fixed chunking ignores all of that structural information.
- **Documents with varying topic density.** Some paragraphs are dense with information; others are filler. Fixed chunking treats them identically.
- **When answer quality matters.** In production systems where wrong answers have consequences (legal, financial, medical), fixed chunking is almost never sufficient.

### Tradeoffs

| Advantage | Disadvantage |
|-----------|-------------|
| Trivially simple to implement | Ignores document structure |
| Deterministic, predictable output | Splits mid-sentence, mid-paragraph |
| Fast, no analysis needed | Topic contamination across boundaries |
| Consistent chunk sizes | No guarantee of semantic coherence |

### Backend Examples

- **Raw server logs:** If you're chunking unstructured log output where each line is relatively independent, fixed chunking at a line-count boundary can work.
- **Chat transcripts:** If you're chunking customer chat logs that are just alternating messages with no structure, fixed chunking by message count is a reasonable start.

---

## Strategy 2: Sliding Window Chunking

### What It Is

Like fixed chunking, but with **overlap** between consecutive chunks. Each chunk starts partway into the previous chunk, creating a "window" that slides across the text.

```
Document: "A B C D E F G H I J K L M N O P Q R S T"
Chunk size: 8 tokens
Overlap: 3 tokens

Chunk 1: "A B C D E F G H"
Chunk 2: "F G H I J K L M"
Chunk 3: "K L M N O P Q R"
Chunk 4: "Q R S T"
```

Tokens `F G H` appear in both Chunk 1 and Chunk 2. This overlap ensures that if important information sits at a chunk boundary, it won't be lost — it will appear in at least one chunk as mid-chunk context.

### When to Use

- **When you must use fixed-size chunking but need to mitigate boundary effects.** Sliding window is fixed chunking's improvement.
- **Narrative text** where ideas flow across paragraph boundaries (e.g., meeting notes, technical write-ups without headers).
- **When you want higher recall at the cost of storage.** Overlapping chunks mean more chunks total, which means more embeddings, more storage, and slightly higher retrieval latency.

### When NOT to Use

- **Cost-sensitive environments.** Overlap increases chunk count by 30-50% depending on overlap ratio. More chunks = more embedding API calls = more vector storage = more cost.
- **Documents with clear boundaries.** If your document has clear sections with headers, overlapping across sections creates the same topic contamination problem.
- **When precision matters more than recall.** Overlapping chunks increase the chance of finding *something* relevant but also increase noise.

### Tradeoffs

| Advantage | Disadvantage |
|-----------|-------------|
| Mitigates boundary splitting | Increases chunk count and storage |
| Better recall than fixed chunking | Duplicate content across chunks |
| Simple to implement | Still ignores document structure |
| Reduced chance of losing context | Higher embedding and storage costs |

### How to Choose Overlap Size

A common heuristic: **10-20% overlap**. If your chunks are 500 tokens, overlap by 50-100 tokens.

Too much overlap (50%+) means most content is duplicated across chunks, wasting storage and potentially skewing retrieval results (the same information appears in multiple chunks, so it gets "extra votes" in retrieval).

Too little overlap (<5%) barely helps at all — you might as well use fixed chunking.

---

## Strategy 3: Sentence-Based Chunking

### What It Is

Split text at sentence boundaries, then group sentences into chunks that stay under a maximum size.

The key difference from fixed chunking: **you never split mid-sentence.** Each chunk contains complete sentences.

```
Source text:
"The refund policy applies to all purchases made within 30 days. Electronic items have a 15-day return window. 
Refunds are processed within 5-7 business days. The original payment method will be credited."

Chunk size: ~2 sentences

Chunk 1: "The refund policy applies to all purchases made within 30 days. Electronic items have a 15-day return window."
Chunk 2: "Refunds are processed within 5-7 business days. The original payment method will be credited."
```

Each chunk is a complete thought. No fragments. No dangling sentences.

### When to Use

- **Well-written prose.** Documentation, articles, policy documents where each sentence is a complete thought.
- **When you need a middle ground** between the simplicity of fixed chunking and the complexity of section-based chunking.
- **FAQ-style content** where each sentence or pair of sentences answers a specific question.

### When NOT to Use

- **Highly technical text** where a single sentence doesn't carry enough meaning (e.g., "Enable the flag." — which flag? For what?).
- **Text with very long sentences.** Legal documents often have 200+ word sentences. Sentennce-based chunking degenerates into one-sentence-per-chunk, which may be too small or too large.
- **Tabular or structured data.** Sentence boundary detection doesn't apply to tables, JSON, or configuration files.

### Tradeoffs

| Advantage | Disadvantage |
|-----------|-------------|
| No mid-sentence splits | Chunk sizes vary (some sentences are 5 words, others are 50) |
| Natural reading boundaries | Doesn't respect section/topic boundaries |
| More coherent embeddings | Sentence detection can be tricky (abbreviations, decimals) |
| Works well for prose | Doesn't work for structured data |

---

## Strategy 4: Section-Based (Structural) Chunking

### What It Is

Use the document's own structure — headers, subheaders, page breaks, sections, chapters — to define chunk boundaries.

```
# Employee Benefits

## Medical Insurance
Full-time employees are eligible for medical insurance...
Coverage begins on the first day of the month...
Three plan tiers are available: Bronze, Silver, and Gold...

## Dental Insurance
Dental coverage is available to all employees...
Preventive care is covered at 100%...
```

Section-based chunking would produce:

```
Chunk 1 (Medical Insurance): "Full-time employees are eligible for medical insurance. 
Coverage begins on the first day of the month... Three plan tiers are available: Bronze, Silver, and Gold..."

Chunk 2 (Dental Insurance): "Dental coverage is available to all employees. 
Preventive care is covered at 100%..."
```

Each chunk maps to exactly one section. The heading becomes metadata attached to the chunk.

### When to Use

- **Structured documents with headers.** This is the most common case in enterprise settings: policy handbooks, API documentation, product manuals, runbooks.
- **When each section covers one topic.** If your documents are well-organized, sections are natural chunk boundaries.
- **When you need metadata.** Section headings provide free metadata that you can use for filtering during retrieval.

### When NOT to Use

- **Documents without clear structure.** Plain text with no headers or sections — section-based chunking has nothing to work with.
- **Sections that are too large.** If a single section is 10 pages long, a single chunk for that section has the same "vague centroid" problem as embedding an entire document. You'll need to sub-chunk within sections.
- **Sections that are too small.** If every heading introduces only one sentence, your chunks will be too granular to carry sufficient context.

### Tradeoffs

| Advantage | Disadvantage |
|-----------|-------------|
| Semantically coherent by design | Requires structured documents |
| Section headings as free metadata | Variable chunk sizes (some sections huge, some tiny) |
| Natural topic boundaries | May need sub-chunking for large sections |
| Easy to maintain traceability to source | Depends on document having consistent formatting |

### Backend Examples

- **API documentation:** Chunk by endpoint. Each endpoint section becomes a chunk with the route, method, parameters, and response format.
- **Confluence/Wiki pages:** Chunk by heading level. H2 headings typically define topics.
- **Database documentation:** Chunk by table. Each table's schema, constraints, and relationships become a chunk.

---

## Strategy 5: Hierarchical Chunking

### What It Is

A multi-level approach where you chunk at different granularities and maintain **parent-child relationships** between chunks.

```
Level 0 (Document):   "Employee Handbook"
Level 1 (Section):    "Benefits Overview"
Level 2 (Subsection): "Medical Insurance"
Level 3 (Paragraph):  "Three plan tiers are available..."
```

All levels are embedded and stored. During retrieval, you can:

1. Search at the most granular level for precision
2. Return the parent chunk for context
3. Use the hierarchy for navigation

### When to Use

- **Long, hierarchically structured documents.** Legal contracts, technical specs, compliance manuals.
- **When users ask questions at different levels of specificity.** Some questions need a specific paragraph; others need an entire section for context.
- **When you want to combine precision and context.** Retrieve the specific paragraph that matches, but also provide the surrounding section so the LLM has enough context.

### When NOT to Use

- **Simple documents** where a single level of chunking is sufficient.
- **Performance-sensitive contexts.** More levels = more chunks = more embeddings = more storage = more retrieval cost.
- **Documents without natural hierarchy.** Flat text or text with inconsistent formatting.

### Tradeoffs

| Advantage | Disadvantage |
|-----------|-------------|
| Best of both precision and context | Significantly more chunks and embeddings |
| Natural navigation structure | Complex implementation |
| Flexible retrieval strategies | Higher storage and cost |
| Can answer both specific and broad questions | Requires well-structured source documents |

### The Architectural Insight

Hierarchical chunking changes your data model. Instead of a flat table of chunks, you need:

```sql
CREATE TABLE chunks (
    id UUID PRIMARY KEY,
    parent_id UUID REFERENCES chunks(id),
    level INT NOT NULL,        -- 0 = document, 1 = section, 2 = subsection, etc.
    heading TEXT,
    content TEXT NOT NULL,
    embedding vector(1536),
    document_id UUID NOT NULL,
    position INT NOT NULL      -- Order within parent
);
```

This is a tree structure in a relational database. You know how to model this — it's the same adjacency list pattern you've used for categories, comments, or org charts.

---

## Strategy 6: Semantic Chunking

### What It Is

Instead of using structure or fixed sizes, semantic chunking uses **the meaning of the text itself** to determine where to split.

The process:

1. Split the text into sentences
2. Compute embeddings for each sentence
3. Compare consecutive sentence embeddings
4. When the similarity between consecutive sentences drops below a threshold, insert a chunk boundary

The idea: sentences that are semantically similar belong in the same chunk. When the topic shifts (indicated by a drop in embedding similarity), you start a new chunk.

### When to Use

- **Unstructured text with topic shifts.** Long meeting transcripts, interview transcripts, conversation logs.
- **Documents where structural markers are missing or unreliable.** Poorly formatted documents, OCR output, scraped web content.
- **When topic boundaries are the most important thing to preserve.** If your primary concern is "each chunk should cover one topic," semantic chunking is the most principled approach.

### When NOT to Use

- **Well-structured documents.** If your documents already have clear headers and sections, section-based chunking is simpler, faster, and equally effective.
- **Cost-sensitive pipelines.** Semantic chunking requires embedding every sentence individually just to determine chunk boundaries. For a 10,000-sentence document, that's 10,000 embedding API calls before you even create the final chunks. This is expensive.
- **Real-time ingestion.** The embedding step makes semantic chunking significantly slower than structural or fixed chunking.
- **Short documents.** If the document is only a few paragraphs, semantic chunking adds complexity for no benefit.

### Tradeoffs

| Advantage | Disadvantage |
|-----------|-------------|
| Chunks are semantically coherent by definition | Very expensive (embeddings for every sentence) |
| Works on unstructured text | Slow — O(n) embedding calls where n = sentence count |
| Adapts to content, not structure | Threshold tuning is non-trivial |
| Captures natural topic boundaries | Results vary by embedding model |

### The Threshold Problem

How different must two consecutive sentences be before you split? This is the **similarity threshold**, and there's no universal answer.

- **Threshold too high (e.g., 0.95):** Very few splits. Chunks are large and may span multiple topics.
- **Threshold too low (e.g., 0.50):** Too many splits. Chunks are tiny, maybe one sentence each.
- **Typical range:** 0.70–0.85 for cosine similarity, but this depends on your embedding model and content domain.

In practice, you tune this threshold empirically by inspecting the chunks produced for representative documents.

---

## C# Implementation

Let's implement these strategies in C#. We'll build a clean, modular design that you can extend.

### The Chunk Model

```csharp
namespace RagHandbook.Chunking;

/// <summary>
/// Represents a single chunk of text extracted from a source document.
/// This is the atomic unit that will be embedded and stored.
/// </summary>
public sealed class TextChunk
{
    /// <summary>
    /// Unique identifier for this chunk.
    /// </summary>
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>
    /// The text content of this chunk.
    /// </summary>
    public required string Content { get; init; }

    /// <summary>
    /// Identifier of the source document this chunk came from.
    /// Used for traceability and citation.
    /// </summary>
    public required string SourceDocumentId { get; init; }

    /// <summary>
    /// The name or path of the source file.
    /// </summary>
    public required string SourceFileName { get; init; }

    /// <summary>
    /// Zero-based index of this chunk within the document.
    /// Used to maintain ordering.
    /// </summary>
    public int ChunkIndex { get; init; }

    /// <summary>
    /// Optional section heading this chunk belongs to.
    /// Populated by section-based and hierarchical chunking.
    /// </summary>
    public string? SectionHeading { get; init; }

    /// <summary>
    /// Optional parent chunk ID for hierarchical chunking.
    /// </summary>
    public Guid? ParentChunkId { get; init; }

    /// <summary>
    /// The hierarchical level (0 = document, 1 = section, 2 = subsection, etc.)
    /// </summary>
    public int Level { get; init; }

    /// <summary>
    /// Character count of the content. Useful for debugging and monitoring.
    /// </summary>
    public int ContentLength => Content.Length;

    /// <summary>
    /// Approximate token count (rough heuristic: 1 token ≈ 4 characters for English).
    /// </summary>
    public int ApproximateTokenCount => Content.Length / 4;

    public override string ToString()
        => $"Chunk[{ChunkIndex}] ({ContentLength} chars) from '{SourceFileName}' " +
           $"{(SectionHeading is not null ? $"Section: {SectionHeading}" : "")}";
}
```

### The Chunking Strategy Interface

```csharp
namespace RagHandbook.Chunking;

/// <summary>
/// Defines a strategy for splitting source text into chunks.
/// Each strategy implements a different chunking approach.
/// </summary>
public interface IChunkingStrategy
{
    /// <summary>
    /// Descriptive name of this chunking strategy.
    /// </summary>
    string StrategyName { get; }

    /// <summary>
    /// Splits the source text into chunks.
    /// </summary>
    /// <param name="text">The full text to chunk.</param>
    /// <param name="sourceDocumentId">Identifier for the source document.</param>
    /// <param name="sourceFileName">Name or path of the source file.</param>
    /// <returns>An ordered list of text chunks.</returns>
    IReadOnlyList<TextChunk> Chunk(string text, string sourceDocumentId, string sourceFileName);
}
```

### Strategy 1: Fixed-Size Chunking

```csharp
namespace RagHandbook.Chunking.Strategies;

/// <summary>
/// Splits text into chunks of a fixed character count.
/// The simplest chunking strategy — use as a baseline or for prototyping.
/// </summary>
public sealed class FixedSizeChunkingStrategy : IChunkingStrategy
{
    private readonly int _chunkSize;

    public string StrategyName => $"FixedSize({_chunkSize} chars)";

    /// <param name="chunkSize">Maximum number of characters per chunk.</param>
    public FixedSizeChunkingStrategy(int chunkSize = 500)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(chunkSize, 0);
        _chunkSize = chunkSize;
    }

    public IReadOnlyList<TextChunk> Chunk(string text, string sourceDocumentId, string sourceFileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        var chunks = new List<TextChunk>();
        int index = 0;

        for (int position = 0; position < text.Length; position += _chunkSize)
        {
            int length = Math.Min(_chunkSize, text.Length - position);
            string content = text.Substring(position, length).Trim();

            if (string.IsNullOrWhiteSpace(content))
                continue;

            chunks.Add(new TextChunk
            {
                Content = content,
                SourceDocumentId = sourceDocumentId,
                SourceFileName = sourceFileName,
                ChunkIndex = index++
            });
        }

        return chunks;
    }
}
```

### Strategy 2: Sliding Window Chunking

```csharp
namespace RagHandbook.Chunking.Strategies;

/// <summary>
/// Fixed-size chunking with overlap between consecutive chunks.
/// Mitigates boundary splitting at the cost of increased chunk count.
/// </summary>
public sealed class SlidingWindowChunkingStrategy : IChunkingStrategy
{
    private readonly int _chunkSize;
    private readonly int _overlapSize;

    public string StrategyName => $"SlidingWindow({_chunkSize} chars, {_overlapSize} overlap)";

    /// <param name="chunkSize">Maximum number of characters per chunk.</param>
    /// <param name="overlapSize">Number of characters to overlap between consecutive chunks.</param>
    public SlidingWindowChunkingStrategy(int chunkSize = 500, int overlapSize = 100)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(chunkSize, 0);
        ArgumentOutOfRangeException.ThrowIfNegative(overlapSize);

        if (overlapSize >= chunkSize)
            throw new ArgumentException(
                $"Overlap ({overlapSize}) must be less than chunk size ({chunkSize}).");

        _chunkSize = chunkSize;
        _overlapSize = overlapSize;
    }

    public IReadOnlyList<TextChunk> Chunk(string text, string sourceDocumentId, string sourceFileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        var chunks = new List<TextChunk>();
        int index = 0;
        int step = _chunkSize - _overlapSize;

        for (int position = 0; position < text.Length; position += step)
        {
            int length = Math.Min(_chunkSize, text.Length - position);
            string content = text.Substring(position, length).Trim();

            if (string.IsNullOrWhiteSpace(content))
                continue;

            chunks.Add(new TextChunk
            {
                Content = content,
                SourceDocumentId = sourceDocumentId,
                SourceFileName = sourceFileName,
                ChunkIndex = index++
            });

            // If we've captured the remainder of the text, stop
            if (position + length >= text.Length)
                break;
        }

        return chunks;
    }
}
```

### Strategy 3: Sentence-Based Chunking

```csharp
using System.Text.RegularExpressions;

namespace RagHandbook.Chunking.Strategies;

/// <summary>
/// Splits text at sentence boundaries and groups sentences into chunks
/// that stay under a maximum size. Never splits mid-sentence.
/// </summary>
public sealed partial class SentenceChunkingStrategy : IChunkingStrategy
{
    private readonly int _maxChunkSize;
    private readonly int _minChunkSize;

    public string StrategyName => $"Sentence({_maxChunkSize} max chars)";

    /// <param name="maxChunkSize">Maximum number of characters per chunk.</param>
    /// <param name="minChunkSize">Minimum characters before starting a new chunk (avoids tiny trailing chunks).</param>
    public SentenceChunkingStrategy(int maxChunkSize = 500, int minChunkSize = 100)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxChunkSize, 0);
        ArgumentOutOfRangeException.ThrowIfNegative(minChunkSize);

        _maxChunkSize = maxChunkSize;
        _minChunkSize = minChunkSize;
    }

    public IReadOnlyList<TextChunk> Chunk(string text, string sourceDocumentId, string sourceFileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        var sentences = SplitIntoSentences(text);
        var chunks = new List<TextChunk>();
        var currentChunkSentences = new List<string>();
        int currentLength = 0;
        int index = 0;

        foreach (var sentence in sentences)
        {
            string trimmed = sentence.Trim();
            if (string.IsNullOrWhiteSpace(trimmed))
                continue;

            // If adding this sentence would exceed max, finalize current chunk
            if (currentLength + trimmed.Length > _maxChunkSize && currentLength >= _minChunkSize)
            {
                chunks.Add(CreateChunk(currentChunkSentences, sourceDocumentId, sourceFileName, index++));
                currentChunkSentences.Clear();
                currentLength = 0;
            }

            currentChunkSentences.Add(trimmed);
            currentLength += trimmed.Length + 1; // +1 for space between sentences
        }

        // Don't forget the last chunk
        if (currentChunkSentences.Count > 0)
        {
            chunks.Add(CreateChunk(currentChunkSentences, sourceDocumentId, sourceFileName, index));
        }

        return chunks;
    }

    private static TextChunk CreateChunk(
        List<string> sentences, string sourceDocumentId, string sourceFileName, int index)
    {
        return new TextChunk
        {
            Content = string.Join(" ", sentences),
            SourceDocumentId = sourceDocumentId,
            SourceFileName = sourceFileName,
            ChunkIndex = index
        };
    }

    /// <summary>
    /// Splits text into sentences using common sentence-ending punctuation.
    /// Handles abbreviations and decimal numbers to avoid false splits.
    /// </summary>
    private static IReadOnlyList<string> SplitIntoSentences(string text)
    {
        // This regex splits on sentence-ending punctuation followed by whitespace and
        // an uppercase letter, which avoids splitting on abbreviations like "Dr." or "U.S."
        // and decimal numbers like "3.14".
        var pattern = SentenceBoundaryRegex();
        var sentences = new List<string>();
        int lastIndex = 0;

        foreach (Match match in pattern.Matches(text))
        {
            // Include the punctuation in the sentence
            int endPos = match.Index + 1;
            sentences.Add(text[lastIndex..endPos].Trim());
            lastIndex = endPos;
        }

        // Add remaining text
        if (lastIndex < text.Length)
        {
            string remaining = text[lastIndex..].Trim();
            if (!string.IsNullOrWhiteSpace(remaining))
                sentences.Add(remaining);
        }

        return sentences;
    }

    [GeneratedRegex(@"(?<=[.!?])\s+(?=[A-Z])")]
    private static partial Regex SentenceBoundaryRegex();
}
```

### Strategy 4: Section-Based Chunking

```csharp
using System.Text.RegularExpressions;

namespace RagHandbook.Chunking.Strategies;

/// <summary>
/// Chunks Markdown-formatted documents by section headers.
/// Each section (defined by # headers) becomes a separate chunk.
/// The section heading is preserved as metadata.
/// </summary>
public sealed partial class SectionChunkingStrategy : IChunkingStrategy
{
    private readonly int _maxChunkSize;

    public string StrategyName => "SectionBased (Markdown headers)";

    /// <param name="maxChunkSize">
    /// Maximum chunk size. Sections larger than this will be sub-chunked at paragraph boundaries.
    /// </param>
    public SectionChunkingStrategy(int maxChunkSize = 2000)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxChunkSize, 0);
        _maxChunkSize = maxChunkSize;
    }

    public IReadOnlyList<TextChunk> Chunk(string text, string sourceDocumentId, string sourceFileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);

        var sections = SplitBySections(text);
        var chunks = new List<TextChunk>();
        int index = 0;

        foreach (var (heading, content) in sections)
        {
            string trimmedContent = content.Trim();
            if (string.IsNullOrWhiteSpace(trimmedContent))
                continue;

            if (trimmedContent.Length <= _maxChunkSize)
            {
                // Section fits in one chunk
                chunks.Add(new TextChunk
                {
                    Content = trimmedContent,
                    SourceDocumentId = sourceDocumentId,
                    SourceFileName = sourceFileName,
                    ChunkIndex = index++,
                    SectionHeading = heading
                });
            }
            else
            {
                // Section too large — sub-chunk at paragraph boundaries
                var subChunks = SubChunkByParagraphs(
                    trimmedContent, heading, sourceDocumentId, sourceFileName, ref index);
                chunks.AddRange(subChunks);
            }
        }

        return chunks;
    }

    /// <summary>
    /// Splits Markdown text into (heading, content) pairs based on header lines.
    /// </summary>
    private static IReadOnlyList<(string? Heading, string Content)> SplitBySections(string text)
    {
        var sections = new List<(string? Heading, string Content)>();
        var headerPattern = MarkdownHeaderRegex();
        var matches = headerPattern.Matches(text);

        if (matches.Count == 0)
        {
            // No headers found — treat entire text as one section
            sections.Add((null, text));
            return sections;
        }

        // Content before the first header
        if (matches[0].Index > 0)
        {
            string preContent = text[..matches[0].Index].Trim();
            if (!string.IsNullOrWhiteSpace(preContent))
                sections.Add((null, preContent));
        }

        for (int i = 0; i < matches.Count; i++)
        {
            string heading = matches[i].Groups[2].Value.Trim();
            int contentStart = matches[i].Index + matches[i].Length;
            int contentEnd = (i + 1 < matches.Count) ? matches[i + 1].Index : text.Length;
            string content = text[contentStart..contentEnd].Trim();

            sections.Add((heading, content));
        }

        return sections;
    }

    /// <summary>
    /// Sub-chunks a large section by splitting at paragraph boundaries (double newlines).
    /// </summary>
    private List<TextChunk> SubChunkByParagraphs(
        string content, string? heading,
        string sourceDocumentId, string sourceFileName,
        ref int globalIndex)
    {
        var chunks = new List<TextChunk>();
        var paragraphs = content.Split(
            ["\n\n", "\r\n\r\n"],
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var currentContent = new List<string>();
        int currentLength = 0;

        foreach (var paragraph in paragraphs)
        {
            if (currentLength + paragraph.Length > _maxChunkSize && currentContent.Count > 0)
            {
                chunks.Add(new TextChunk
                {
                    Content = string.Join("\n\n", currentContent),
                    SourceDocumentId = sourceDocumentId,
                    SourceFileName = sourceFileName,
                    ChunkIndex = globalIndex++,
                    SectionHeading = heading
                });
                currentContent.Clear();
                currentLength = 0;
            }

            currentContent.Add(paragraph);
            currentLength += paragraph.Length + 2; // +2 for paragraph separator
        }

        if (currentContent.Count > 0)
        {
            chunks.Add(new TextChunk
            {
                Content = string.Join("\n\n", currentContent),
                SourceDocumentId = sourceDocumentId,
                SourceFileName = sourceFileName,
                ChunkIndex = globalIndex++,
                SectionHeading = heading
            });
        }

        return chunks;
    }

    [GeneratedRegex(@"^(#{1,6})\s+(.+)$", RegexOptions.Multiline)]
    private static partial Regex MarkdownHeaderRegex();
}
```

### A Simple File Reader

```csharp
namespace RagHandbook.Chunking;

/// <summary>
/// Reads source documents from the file system.
/// Supports plain text and Markdown files.
/// </summary>
public static class DocumentReader
{
    /// <summary>
    /// Reads a text file and returns its content.
    /// </summary>
    public static async Task<string> ReadAsync(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"Document not found: {filePath}");

        string extension = Path.GetExtension(filePath).ToLowerInvariant();

        return extension switch
        {
            ".txt" or ".md" or ".markdown" => await File.ReadAllTextAsync(filePath),
            ".json" => await File.ReadAllTextAsync(filePath),
            ".csv" => await File.ReadAllTextAsync(filePath),
            _ => throw new NotSupportedException(
                $"File type '{extension}' is not supported. " +
                $"Supported types: .txt, .md, .markdown, .json, .csv")
        };
    }
}
```

### Comparing Strategies: A Practical Example

```csharp
using RagHandbook.Chunking;
using RagHandbook.Chunking.Strategies;

namespace RagHandbook.Examples;

/// <summary>
/// Demonstrates how different chunking strategies produce different results
/// from the same source document. Run this to build intuition about
/// chunk quality and tradeoffs.
/// </summary>
public static class ChunkingComparison
{
    public static async Task RunComparison(string filePath)
    {
        Console.WriteLine($"=== Chunking Strategy Comparison ===");
        Console.WriteLine($"Source file: {filePath}");
        Console.WriteLine();

        string text = await DocumentReader.ReadAsync(filePath);
        Console.WriteLine($"Document length: {text.Length} characters");
        Console.WriteLine();

        string docId = Guid.NewGuid().ToString();
        string fileName = Path.GetFileName(filePath);

        // Define strategies to compare
        IChunkingStrategy[] strategies =
        [
            new FixedSizeChunkingStrategy(chunkSize: 500),
            new SlidingWindowChunkingStrategy(chunkSize: 500, overlapSize: 100),
            new SentenceChunkingStrategy(maxChunkSize: 500),
            new SectionChunkingStrategy(maxChunkSize: 1000)
        ];

        foreach (var strategy in strategies)
        {
            var chunks = strategy.Chunk(text, docId, fileName);

            Console.WriteLine($"--- {strategy.StrategyName} ---");
            Console.WriteLine($"  Chunks produced: {chunks.Count}");
            Console.WriteLine($"  Avg chunk size:  {chunks.Average(c => c.ContentLength):F0} chars");
            Console.WriteLine($"  Min chunk size:  {chunks.Min(c => c.ContentLength)} chars");
            Console.WriteLine($"  Max chunk size:  {chunks.Max(c => c.ContentLength)} chars");
            Console.WriteLine();

            // Show first 2 chunks for inspection
            for (int i = 0; i < Math.Min(2, chunks.Count); i++)
            {
                var chunk = chunks[i];
                string preview = chunk.Content.Length > 120
                    ? chunk.Content[..120] + "..."
                    : chunk.Content;
                Console.WriteLine($"  Chunk {i}: {preview}");
                Console.WriteLine($"           [{chunk.ContentLength} chars" +
                                  $"{(chunk.SectionHeading is not null ? $", Section: {chunk.SectionHeading}" : "")}]");
                Console.WriteLine();
            }

            Console.WriteLine();
        }
    }
}
```

---

## Common Beginner Mistakes

### Mistake 1: "Just Split Every 500 Characters"

This is the default in many tutorials, and it produces the worst chunk quality. It ignores document structure, splits mid-sentence, and creates chunks that don't correspond to any semantic unit.

**Fix:** Start with sentence-based chunking as your minimum. If your documents have headers, use section-based chunking. Fixed-size chunking should only be used for prototyping.

### Mistake 2: Ignoring Metadata

Many beginners treat chunks as anonymous text blobs. They don't track which document a chunk came from, which section it belongs to, or where it appears in the document.

**Fix:** Always attach metadata to chunks: source file, section heading, page number, timestamp, author, document type. This metadata is critical for filtering, citation, and debugging.

### Mistake 3: Not Inspecting Chunks

Engineers often build a chunking pipeline, run it, and immediately move on to embedding without ever looking at what the chunks actually contain.

**Fix:** Before you embed anything, inspect your chunks. Print them. Read them. Ask yourself: *"If I read this chunk in isolation, would I understand what it's about?"* If the answer is no, your chunking strategy needs work.

### Mistake 4: One Strategy for All Document Types

Your document corpus likely contains different types of documents: structured policy docs, unstructured meeting notes, tabular data, API specs. Using the same chunking strategy for all of them is a mistake.

**Fix:** Build a routing layer that selects the chunking strategy based on document type or metadata. Section-based for docs with headers. Sentence-based for unstructured prose. Custom parsers for tables and structured data.

### Mistake 5: Chunks That Are Too Small

In an attempt to be as precise as possible, some engineers create very small chunks (50-100 characters). These chunks are too short to carry meaningful context, producing embeddings that are vague and unreliable.

**Fix:** A good chunk should be at least 100-200 characters and typically 300-800 characters. It should contain enough context that the LLM can write a meaningful answer based on that single chunk.

### Mistake 6: Chunks That Are Too Large

Some engineers go the other direction and create 2000+ character chunks to "give the LLM more context." But large chunks are harder to match precisely, and they may contain irrelevant information that dilutes the relevance signal.

**Fix:** Keep chunks under 1000 characters as a general guideline. If a topic requires more context, use hierarchical chunking and retrieve the parent chunk alongside the matched child.

### Mistake 7: Discarding Overlapping Section Content

When a piece of critical information spans two sections (e.g., a condition in Section A that affects a policy in Section B), section-based chunking may split them apart. Neither chunk alone tells the full story.

**Fix:** Consider adding a small overlap between sections (the last sentence of the previous section prepended to the next section). Or use sliding window chunking with section-aware boundaries.

---

## The Bottom Line: Why Chunking Quality > Model Quality

Here is a summary of the principle that should guide all your RAG work:

| Factor | Impact on Answer Quality |
|--------|------------------------|
| **Chunking quality** | Determines whether the right information can be found AT ALL |
| **Embedding model quality** | Determines how well meaning is captured in vectors |
| **Retrieval strategy** | Determines which chunks are selected from candidates |
| **LLM quality** | Determines how well the selected context is turned into an answer |
| **Prompt engineering** | Determines how the LLM interprets and uses the context |

Note the ordering. **Chunking is the foundation.** If the right information is not in any chunk (because it was split across two chunks, or buried in a chunk with irrelevant information), no model can find it, and no LLM can use it.

This is why senior RAG engineers spend more time on data preparation than on model selection. The data preparation is where the quality ceiling is set. Everything else operates below that ceiling.

---

## ✅ Module 2 Complete

You now understand:

- **Six chunking strategies** and when each is appropriate
- **Why chunk quality determines system quality** more than model choice
- **How to implement** each strategy in C# with clean, extensible design
- **Seven common mistakes** that beginners make with chunking
- **Why this is a backend engineering problem**, not an AI problem

**Do not rush through chunking.** If your chunks are bad, nothing downstream can fix it. Spend time here. Inspect your chunks. Iterate on your strategy. This is where RAG systems are won or lost.

Next: **Module 3 — Embeddings Deep Dive (Mathematics Without Fear)**
