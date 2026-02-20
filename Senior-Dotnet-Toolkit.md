# 🛡️ Senior .NET Engineer: Strategic & Tactical Toolkit

## 📋 Section 1: The "Safe-Code" Checklist
*Tactical checks to perform before every Pull Request or during a live coding interview.*

### 1. Loop & Logic Integrity
- [ ] **Boundary Check:** Did I test for `null`, `Empty`, and a length of `1`?
- [ ] **Directional Logic:** Is my loop condition correct? (e.g., `start < end` vs `start > end`).
- [ ] **The +1 Rule:** When calculating length from indices, am I adding 1? `(right - left + 1)`.

### 2. Collection & State Safety
- [ ] **Thread Safety:** If this is a `Singleton` or `Static` field, am I using `ConcurrentDictionary` or `locks`?
- [ ] **HashSet/Set Management:** When sliding a window, am I removing the *leftmost* element or the current one by mistake?

### 3. Resource Stewardship
- [ ] **N+1 Avoidance:** Are there any database calls inside my `foreach` or `while` loops?
- [ ] **Memory Management:** Am I using `IQueryable` for filtering, or am I accidentally pulling 1M rows into RAM with `.ToList()`?
- [ ] **Pagination:** Is there a `.Take(N)` on every list returned to the UI?

---

## 🏛️ Section 2: Architectural "Senior" Cheat Sheet
*High-level principles for System Design and Code Reviews.*

### 1. Concurrency & Data Integrity
* **The "Double Spend" Problem:** Use **Database Transactions** to ensure atomicity. If Step A succeeds but Step B fails, the whole operation must roll back.
* **Lost Updates:** Implement **Optimistic Concurrency** using a `RowVersion` (Timestamp) column to prevent users from overwriting each other's changes.
* **Atomic Updates:** Whenever possible, perform math in the SQL query: `UPDATE Wallets SET Balance = Balance - 10`.



### 2. Distributed System Reliability
* **The Outbox Pattern:** Never call an external API (Email, SMS, Payment) inside a DB Transaction. Save the "intent" to the DB first, then process it via a background worker.
* **Idempotency:** Ensure your methods can be called multiple times with the same `CorrelationId` without duplicating side effects.
* **Graceful Degradation:** Use **CancellationToken** throughout the stack so that a timed-out request releases resources immediately.



### 3. EF Core / Database Performance
* **AsNoTracking:** Use this for read-only operations to save memory and CPU cycles.
* **Batch Updates:** Group multiple changes into a single `SaveChangesAsync()` call to reduce database round-trips.
* **Index Awareness:** Ensure the columns you use in `.Where()` or `.OrderBy()` are indexed in the database.



---

## 🧠 Section 3: The Interview "Senior Pivot"
*How to handle mistakes and explain complex topics.*

| Situational Reality | The Senior Response |
| :--- | :--- |
| **You made a logic bug** | "I've identified a logic inversion here. I'll correct it to handle the boundary case correctly." |
| **Asked to scale a service** | "I would move the heavy processing to an asynchronous background worker and use a message queue for backpressure." |
| **Reviewing bad code** | "This code introduces a 'Lost Update' risk and has a 'N+1' performance bottleneck. We should use a transaction and eager loading." |

---

## 📖 Glossary for Senior Roles
* **ACID:** Atomicity, Consistency, Isolation, Durability.
* **Race Condition:** When the system's behavior depends on the sequence or timing of threads.
* **Idempotency:** A property where an operation can be applied multiple times without changing the result beyond the initial application.
* **Cache Stampede:** When multiple threads try to update a cache at the exact same time because the key expired.