# Command Pattern in .NET Backend Systems

> **Design Patterns Interview Guide**  
> For Senior .NET Developers preparing for top-tier product company interviews

---

## Table of Contents
1. [Real-World Backend Scenario](#1-real-world-backend-scenario)
2. [The Code Smell / Problem Shape](#2-the-code-smell--problem-shape)
3. [Pattern Recognition Triggers](#3-pattern-recognition-triggers)
4. [Refactored Design (Realistic C#)](#4-refactored-design-realistic-c)
5. [Performance & Trade-Off Analysis](#5-performance--trade-off-analysis)
6. [Where This Exists in Real .NET](#6-where-this-exists-in-real-net)
7. [Interview Lens (60-Second Explanation)](#7-interview-lens-60-second-explanation)

---

⸻

### 1. REAL-WORLD BACKEND SCENARIO

⸻

**Business Problem: Asynchronous Background Job Processing (Document Export)**

Your enterprise SaaS application allows users to export massive financial ledgers to PDF or CSV. Because these ledgers contain millions of rows, generating the document takes 3 to 5 minutes. 

You cannot process this synchronously on the web thread; the HTTP request would timeout, and it would lock up the web server's thread pool. 

Instead, when the user clicks "Export," you need to package up the *intent* to generate the document—along with all the filters they selected (date range, specific accounts)—and put it on a background queue (like Hangfire, RabbitMQ, or an in-memory `Channel<T>`). Later, a background worker will pull that "intent" off the queue and execute it. 

Furthermore, you need to track the status of this execution ("Pending", "Running", "Failed"), and potentially allow the user to easily cancel the operation if it hasn't finished yet.

⸻

### 2. THE CODE SMELL / PROBLEM SHAPE

⸻

The classic mistake is failing to encapsulate the "request for action" as an object, resulting in tight coupling between the trigger (the web request) and the execution (the background processor), often using generic, untyped property bags.

**The "Tight Coupling / Parameter Explosion" Approach:**

```csharp
[ApiController]
public class ExportController : ControllerBase
{
    private readonly IBackgroundJobQueue _queue;

    [HttpPost("export/pdf")]
    public IActionResult ExportPdf(DateTime startDate, DateTime endDate, int tenantId, string createdBy)
    {
        // SMELL: We are queuing a massive method signature. 
        // If we add a new filter (e.g., "AccountStatus"), we have to change the 
        // controller, the queue interface, and the background worker signature.
        _queue.EnqueuePdfExport(startDate, endDate, tenantId, createdBy);
        
        return Accepted();
    }
}

// In the Background Worker
public class BackgroundQueueWorker 
{
    private readonly IReportGenerator _reportGenerator;

    // SMELL: The worker is tightly bound to specific operation parameters.
    // What happens if we add CSV exports which require different parameters?
    public async Task ProcessPdfExportAsync(DateTime startDate, DateTime endDate, int tenantId, string createdBy)
    {
        await _reportGenerator.GeneratePdfAsync(startDate, endDate, tenantId, createdBy);
    }
}
```

**Why it works initially:** 
Passing 4 primitive parameters to a background method is straightforward when you only have one type of background job.

**Why it becomes a maintenance nightmare:**
*   **Parameter Bloat:** As business requirements grow, `EnqueuePdfExport` ends up taking 15 parameters.
*   **Lack of Polymorphism:** When the business asks for CSV exports, Word exports, or Data Syncs, the `IBackgroundJobQueue` interface explodes with dozens of highly specific methods (`EnqueueCsvExport`, `EnqueueSync`). The background worker turns into a giant `switch` statement checking what type of job it just received.
*   **No Invocation History:** Because the request is just a method call, you cannot easily serialize the parameters to a database table to keep an "Audit Log" of exactly who requested what report and when.

⸻

### 3. PATTERN RECOGNITION TRIGGERS

⸻

**Mental signals that scream "Use the Command Pattern":**
*   "I need to decouple the object that *invokes* the operation from the object that knows how to *perform* it."
*   "I need to take a method call, serialize it to JSON, store it in Redis or SQL, and execute it 5 minutes from now."
*   "I need to queue requests, schedule them, log them, or allow them to be undone (compensation logic)."
*   "I am passing an exploded list of 8 parameters down through 4 layers of architecture just to trigger a background process."

**Keywords in Requirements:**
*   "Background Jobs / Hangfire"
*   "CQRS (Command Query Responsibility Segregation)"
*   "Message Queue / Message Bus"
*   "Audit trailing / Undo"
*   "Delayed execution"

**When NOT to use it:**
*   **Simple Synchronous CRUD:** If the API controller receives a `CreateUserDto` and immediately calls `_repository.Save(user)`, forcing that into a `CreateUserCommand` and routing it through a Mediator is textbook over-engineering (unless you are strictly adhering to a global CQRS architecture for consistency).

⸻

### 4. REFACTORED DESIGN (REALISTIC C#)

⸻

We encapsulate all the parameters needed to perform the action into an immutable `Command` object. We then create a specific `Handler` that knows how to execute that command.

**1. The Command (The Objectified Request):**
Notice this is a pure data structure. It contains NO logic. It implements a marker interface (or a MediatR interface).

```csharp
// Using C# 9+ Records makes Commands pure, immutable, and easily serializable
public record ExportToPdfCommand(
    int TenantId, 
    DateTime StartDate, 
    DateTime EndDate, 
    string RequestedByUserId
) : ICommand; 

// Marker interface (often replaced by MediatR's IRequest)
public interface ICommand { } 
```

**2. The Command Handler (The Execution Logic):**
This class knows exactly what to do when it receives an `ExportToPdfCommand`.

```csharp
public interface ICommandHandler<in TCommand> where TCommand : ICommand
{
    Task ExecuteAsync(TCommand command, CancellationToken ct);
}

public class ExportToPdfCommandHandler : ICommandHandler<ExportToPdfCommand>
{
    private readonly IReportGenerator _reportGenerator;
    private readonly IEmailSender _emailSender;

    public ExportToPdfCommandHandler(IReportGenerator reportGenerator, IEmailSender emailSender)
    {
        _reportGenerator = reportGenerator;
        _emailSender = emailSender;
    }

    public async Task ExecuteAsync(ExportToPdfCommand command, CancellationToken ct)
    {
        // Execute the heavy background logic
        var fileUrl = await _reportGenerator.GeneratePdfAsync(
            command.TenantId, 
            command.StartDate, 
            command.EndDate, 
            ct);

        // Send the result
        await _emailSender.SendAttachmentAsync(command.RequestedByUserId, fileUrl);
    }
}
```

**3. The Invoker (The API Controller & Queue):**
The invoker only knows about the generic concept of a "Command". It doesn't know about PDFs, start dates, or reports.

```csharp
[ApiController]
public class ExportController : ControllerBase
{
    private readonly IBackgroundMessageBus _messageBus;

    public ExportController(IBackgroundMessageBus messageBus)
    {
        _messageBus = messageBus;
    }

    [HttpPost("export/pdf")]
    public async Task<IActionResult> ExportPdf([FromBody] ExportRequestDto dto)
    {
        // 1. Instantiate the Command object
        var command = new ExportToPdfCommand(
            CurrentTenant.Id, 
            dto.StartDate, 
            dto.EndDate, 
            CurrentUser.Id);

        // 2. Hand it to the Invoker (the queue). 
        // The Command is happily serialized to JSON and stored for later.
        await _messageBus.EnqueueAsync(command);

        return Accepted(new { Message = "Report is generating in the background." });
    }
}
```

⸻

### 5. PERFORMANCE & TRADE-OFF ANALYSIS

⸻

*   **Runtime Overhead:** Negligible. You allocate a small Data Transfer Object (the Command record) and rely on the DI container to resolve the Handler.
*   **Serialization Costs:** Because commands are often serialized to a queue (RabbitMQ) or database (Hangfire/Outbox), you pay the cost of JSON serialization/deserialization. This requires commands to contain purely primitive data types or simple strings (e.g., pass `UserId`, do NOT pass the massive `User` entity object into the Command constructor).
*   **Cognitive Complexity & File Explosion:** This is the primary trade-off of the Command pattern (and CQRS). What used to be a single 5-line controller method now requires three files: `CreateUserDto.cs`, `CreateUserCommand.cs`, and `CreateUserCommandHandler.cs`. This "file explosion" irritates developers on small projects.
*   **Testability:** Supremely high. You instantiate a `ExportToPdfCommand`, pass it directly to the `ExportToPdfCommandHandler.ExecuteAsync()` method in your xUnit test, and verify the outputs.
*   **Auditability:** Perfect. Because every action that changes state in your system is represented as a physical C# class (`ICommand`), you can wrap your entire application in a single Decorator/Middleware that logs every incoming command, its JSON payload, the user who triggered it, and the execution time.

⸻

### 6. WHERE THIS EXISTS IN REAL .NET

⸻

The Command pattern is the absolute backbone of modern enterprise .NET architectures.

*   **CQRS and MediatR:** The `MediatR` library is entirely built upon the Command pattern. Your `IRequest` is the Command, and your `IRequestHandler` is the Command Handler. MediatR acts as the in-memory Invoker/Bus.
*   **ICommand in WPF / MAUI:** The literal `System.Windows.Input.ICommand` interface. UI Buttons bind to Commands, decoupling the UI click event from the ViewModel logic. 
*   **Entity Framework Core Migrations:** When you execute `Update-Database`, EF Core doesn't just run raw SQL. It builds an `IMigrationCommand` containing the SQL, which allows EF to preview the script, execute it, or (crucially) undo it.
*   **Hangfire / MassTransit / RabbitMQ:** Every message you publish to a queue to trigger a background job is a Command.

⸻

### 7. INTERVIEW LENS (60-SECOND EXPLANATION)

⸻

**The 60-Second Explanation:**
"The Command pattern encapsulates a request as an object, thereby letting you parameterize clients with different requests, queue or log requests, and support undoable operations. In a modern .NET backend, we see this primarily through CQRS (via MediatR) or background job processing (like MassTransit or Hangfire). Instead of an API Controller directly executing a massive parameter-heavy method to generate a PDF, the controller instantiates an `ExportPdfCommand` object containing just the data needed. This Command is handed to a Message Bus, which perfectly decouples the 'Invoker' from the 'Receiver'. This allows the command to be easily serialized to JSON, delayed, retried, or executed on a completely different background microservice."

**Typical Follow-Up Questions:**
*   *"What is the difference between CQRS and the Command Pattern?"*
    *   **Answer:** The Command pattern is a localized behavioral design pattern detailing how to objectify a request. CQRS (Command Query Responsibility Segregation) is an *architectural* pattern that splits your entire system's Read models (Queries) away from your Write models (Commands). CQRS *uses* the Command pattern to handle the write side.
*   *"What should you never put inside a Command object?"*
    *   **Answer:** Entities or Infrastructure objects. A Command should never hold an Entity Framework `DbContext`, an `ILogger`, or a fully populated `User` aggregate root. It should only hold primitive data types (like `Guid UserId` or `string Email`) so it can be safely serialized to JSON and sent across the network to a queue.
*   *"What is the difference between an Event and a Command?"*
    *   **Answer:** Intent and Temporal direction. A **Command** is an imperative instruction to do something in the future (`CreateUserCommand`). It can be rejected (e.g., validation fails). An **Event** is a statement of historical fact regarding something that *already happened* (`UserCreatedEvent`). It cannot be rejected because it's already in the past.
