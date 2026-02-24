# Module 6 — What LLM Is and Isn't Doing

> *"The biggest misconception in RAG is that the LLM is doing the heavy lifting. It isn't. Your backend code does the heavy lifting. The LLM is the last step — reading what you gave it and writing a response."*

---

## Why This Module Exists

Engineers who build their first RAG system often attribute too much intelligence to the LLM. They believe the LLM is "searching," "understanding," "verifying," or "reasoning" about their data.

It isn't doing any of those things.

Understanding precisely what the LLM is and isn't doing prevents a class of architectural mistakes, debugging dead-ends, and misplaced optimization efforts that waste weeks of engineering time.

---

## What an LLM Actually Is

### A Probabilistic Next-Token Predictor

An LLM does one thing: **predict the most likely next token given the tokens that came before it.**

"Token" is the unit of text the model works with. For most models, a token is roughly 3-4 characters. The word "embedding" is two tokens: "embed" + "ding". The word "the" is one token.

When you send a prompt to GPT-4, here's what happens at the lowest level:

```
Input:   "The capital of France is"
Model:   Probabilities for next token:
         "Paris"     → 97.3%
         "a"         → 0.8%
         "located"   → 0.5%
         "called"    → 0.4%
         ...

Model selects: "Paris"

Input becomes: "The capital of France is Paris"
Model:   Probabilities for next token:
         "."         → 89.1%
         ","         → 6.2%
         " and"      → 2.1%
         ...

Model selects: "."

Output: "Paris."
```

This process repeats token by token until the model generates a stop token or reaches the maximum length. The entire output is produced one token at a time, each conditioned on everything that came before it.

### The Analogy: World's Best Autocomplete

You use autocomplete every day on your phone. You type "How are" and your phone suggests "you." The phone predicted the next word based on patterns it has seen.

An LLM is the same concept, scaled to an extraordinary degree:

| Feature | Phone Autocomplete | LLM |
|---------|-------------------|-----|
| Training data | Your text messages | Trillions of tokens from the internet |
| Context window | Last few words | 128,000+ tokens |
| Vocabulary | ~50,000 words | ~100,000 tokens |
| Pattern complexity | Word sequences | Multi-paragraph reasoning patterns |
| Output | One word suggestion | Full essays, code, analysis |

The LLM isn't "thinking." It is performing pattern completion at a scale where the patterns are so complex that the output appears intelligent, coherent, and knowledgeable.

---

## What the LLM IS Doing in a RAG Pipeline

In the RAG pipeline you built in Module 5, the LLM does exactly three things:

### 1. Reading the Provided Context

When you construct the prompt with retrieved chunks, the LLM processes every token in that prompt. It "reads" the context you provided — the chunks about PTO policies, medical insurance, etc. This reading is the LLM computing attention patterns across all the tokens in the prompt.

### 2. Following the Instructions in the Prompt

Your prompt said: *"Answer using ONLY the information in the context. Cite which source you used."* The LLM follows these instructions because it has been trained to follow instructions (instruction-tuned models). It's not "understanding" the rule in a philosophical sense — it has seen millions of examples where following instructions produced outputs that received positive feedback during training.

### 3. Generating a Response Token by Token

Based on the context, the instructions, and the question, the LLM predicts the most likely response token by token. Each token is the highest-probability continuation given everything before it.

That's it. Three things: read, follow instructions, generate.

---

## What the LLM Is NOT Doing

### The LLM Does NOT Search Your Database

This is the most common misconception. The LLM has no connection to your database. It cannot execute SQL queries. It cannot call pgvector. It has no network access during generation. It does not know your database exists.

**Your backend code** connects to PostgreSQL, runs the cosine similarity query, retrieves the top K chunks, and puts them in the prompt. The LLM only sees the final prompt — it has no idea those chunks came from a database.

**The analogy:** Imagine a brilliant student taking an open-book exam. The student doesn't go to the library. A librarian (your backend code) finds the right pages and puts them on the student's desk. The student reads those pages and writes an answer. The student never enters the library. The student doesn't even know the library exists.

### The LLM Does NOT Compute Similarity

The LLM does not compute cosine similarity or any other distance metric. It does not compare embedding vectors. It does not determine which documents are "relevant."

**pgvector** computes similarity. Your SQL query with the `<=>` operator finds the nearest vectors. The LLM is not involved in this step at all.

**The analogy:** A search engine (your retrieval system) finds the relevant web pages. A human reader (the LLM) reads those pages and writes a summary. The human reader didn't run the search algorithm.

### The LLM Does NOT Verify Truth

The LLM cannot determine whether the context you provided is factually correct. If you give it a chunk that says "The Earth is flat," the LLM will use that context and may produce an answer based on it.

The LLM does not:
- Cross-reference your chunks against a "truth database"
- Verify dates, numbers, or names in the context
- Detect if a chunk is outdated, incorrect, or misleading

**Your system design** must ensure that the chunks in your vector store are accurate and up-to-date. The LLM trusts whatever you give it.

**The analogy:** A translator translates whatever document you hand them. If the document is wrong, the translation is faithful to the wrong document. The translator doesn't fact-check the source material.

### The LLM Does NOT Remember Previous Questions

Each API call to the LLM is stateless. The LLM does not remember the question you asked 5 minutes ago. It does not build a mental model of the conversation over time.

If you want conversation history, **you** must maintain it in your application code and include previous exchanges in the prompt. The LLM "remembers" only because you put the conversation history in the prompt — giving it more text to read.

```
Your code maintains: List<Message> conversationHistory
Each new prompt includes: all previous messages + new question + new context
The LLM sees: one big prompt with everything it needs
```

### The LLM Does NOT Know What It Doesn't Know

Arguably the most dangerous property: the LLM has no internal mechanism for "I don't know." It always produces output. If the context doesn't contain the answer, and your prompt doesn't explicitly instruct it to say "I don't know," the LLM will generate a plausible-sounding answer from its training data.

This is why your prompt in Module 5 includes:

```
If the context does not contain enough information to answer the question,
say "I don't have enough information in the provided documents to answer this question."
```

Without this instruction, the LLM will fill the gap with pattern-completed text that sounds authoritative but is fabricated.

---

## Why RAG Makes the LLM Grounded

Without RAG, the LLM generates from its training data — which doesn't include your company's information. It hallucinates.

With RAG, the LLM generates from **the specific context you retrieved and provided in the prompt**. The context comes from your actual documents, stored in your database, retrieved by your search query.

```
Without RAG:
  User → LLM → [generates from training data] → probably wrong about your data

With RAG:
  User → Your Code → [search your DB] → [retrieve relevant chunks] →
  → [construct prompt with chunks] → LLM → [generates from provided context] →
  → grounded in your actual data
```

The LLM's behavior hasn't changed. It's still a next-token predictor. But the tokens it predicts from are now your actual data, not generic internet patterns.

RAG doesn't make the LLM smarter. RAG **gives the LLM the right information to be smart about.**

---

## The Roles in a RAG System

| Component | Role | Analogy |
|-----------|------|---------|
| **Your documents** | The knowledge source | The library's book collection |
| **Chunking** | Organizing knowledge into searchable units | Cataloging and indexing books |
| **Embedding model** | Creating searchable representations of meaning | The card catalog system |
| **Vector database** | Storing and efficiently searching representations | The library's catalog drawers |
| **Retrieval logic** | Finding the right information for a question | The librarian finding the right book |
| **Prompt construction** | Presenting information to the reader clearly | Opening the book to the right page |
| **LLM** | Reading the presented information and writing a response | The brilliant student in the exam |

Notice where the LLM appears: at the very end. It is the last step. Everything before it is backend engineering. **You** are the librarian. The LLM is the reader.

---

## Common Debugging Mistakes from Misunderstanding LLM's Role

### Mistake 1: "The LLM gave a wrong answer, let's use a better model"

**Reality:** In 8 out of 10 cases, the wrong answer is because of bad retrieval, not a bad model. Check what chunks were retrieved. If the right chunks weren't in the prompt, no model can help.

**Debug step 1:** Print the retrieved chunks. Are they relevant to the question? If not, your retrieval is the problem.

### Mistake 2: "The LLM isn't finding information in our documents"

**Reality:** The LLM isn't searching your documents. Your retrieval system is. If the LLM says "I don't have information about X," check whether your retrieval system returned chunks about X.

**Debug step 1:** Run the retrieval query independently. What does the vector search return?

### Mistake 3: "The LLM is ignoring our context and making things up"

**Reality:** This usually means either (a) the context is too long and the LLM is losing focus, (b) the prompt doesn't strongly enough instruct the LLM to stay grounded, or (c) the temperature is too high (adding randomness to generation).

**Fix:** Lower temperature to 0.0-0.2 for factual tasks. Strengthen the grounding instruction. Reduce context size by retrieving fewer, more relevant chunks.

### Mistake 4: "We need to fine-tune the LLM to work better with our data"

**Reality:** Fine-tuning changes the model's weights to bias it toward your domain. But in RAG, the model reads the context you provide — you don't need it to internalize your data at the weight level. Fine-tuning is almost never necessary for RAG.

**When fine-tuning actually helps:** When you want the model to respond in a specific format, tone, or style that general instruction following doesn't achieve. This is about form, not content.

---

## The One-Sentence Summary

**The LLM is a probabilistic text generator that reads whatever you put in the prompt and writes a response based on statistical patterns. It does not search, retrieve, verify, or remember anything. Your code does all of that. The LLM is the last mile.**

---

## ✅ Module 6 Complete

You now understand:

- The LLM is a **next-token predictor**, not a knowledge base or search engine
- In RAG, the LLM's role is limited to **reading provided context and writing responses**
- The LLM does NOT search, compute similarity, verify truth, or remember
- RAG **grounds** the LLM by controlling what information it sees
- Most RAG debugging problems are **retrieval problems**, not model problems
- Fine-tuning is almost never the right solution for RAG quality issues

Next: **Module 7 — From Junior RAG to Senior RAG**
