# Stage 3 Review Report

## Scope reviewed

This review compares the supplied project source with the CS312 Stage 3 requirements previously shared in the conversation: asynchronous database grade analysis, progress and cancellation, persistent bidirectional TCP communication with multiple clients, safe UI updates and cleanup, and integration into the existing Student Grades Management System.

## Source review

| Requirement | Source review |
|---|---|
| Real database grade analysis | Implemented: reads `dbo.Grades.Score` from `StudentGradesDB` |
| Asynchronous database access | Implemented with async SqlClient connection, command, and reader APIs; helper continuations use `ConfigureAwait(false)` |
| Progress reporting | Implemented with `IProgress<T>` / `Progress<T>`, processed count, percentage, and a progress bar |
| Cancellation | Implemented with `CancellationTokenSource` and `CancellationToken` |
| Result summary | Implemented: processed record count and average score |
| TCP server and client | Implemented using `TcpListener`, `TcpClient`, and async stream operations |
| Multiple simultaneous clients | Implemented using independent peer objects and concurrent dictionaries; each received line is broadcast to all connected peers |
| Bidirectional messages | Implemented: clients send messages and receive server broadcasts |
| Persistent connections | Implemented using a read loop that remains active until disconnect/shutdown |
| Message framing and encoding | Implemented using UTF-8 newline-delimited messages |
| Synchronized writes | Implemented using a per-peer `SemaphoreSlim` |
| Thread-safe UI updates | Implemented through a UI-thread dispatch helper |
| Error/disconnect handling | Implemented with connection and read/write exception handling |
| Navigation integration | Present on Dashboard, Students, Courses, Grades, and Reports |
| Existing CRUD/database files | Preserved; the Stage 3 review changes do not alter the existing CRUD or database schema |

## Changes made during this review

1. Made peer disposal idempotent. Stopping the server or disconnecting clients can no longer dispose the same peer twice.
2. Kept each peer's write semaphore alive while an in-flight asynchronous send may still need to release it.
3. Tracked server peer handlers and outbound reader tasks, then awaited them during disconnect/shutdown.
4. Changed form closing to cancel the first synchronous close attempt, finish asynchronous cleanup, and then close the form.
5. Waited for the accept loop to stop before taking the final snapshot of accepted server peers, preventing a just-accepted client from escaping shutdown cleanup.
6. Kept the existing grade-analysis, progress, and cancellation behavior intact while configuring the database helper's asynchronous continuations with `ConfigureAwait(false)`. This keeps record processing and the final in-memory average calculation away from the Windows Forms UI synchronization context; `Progress<T>` still posts progress updates to the UI context captured by the form.
7. Added completion cleanup for tracked server-peer and outbound-reader tasks so completed task entries do not accumulate for the lifetime of the form.
8. Added the Lab 13 broadcast flow: a client message is logged and broadcast to a stable snapshot of all connected peers. Per-peer `SemaphoreSlim` gates serialize writes, and no collection lock is held during asynchronous network I/O.
9. Changed the in-form multi-client test sender to use one outbound connection per message, so a single incoming line is broadcast once to all connected clients instead of being duplicated by every local test connection.

## Lab distinction

- The integrated Stage 3 application uses asynchronous I/O directly for SQL and TCP operations. It does not need `Task.Run()` around these already-asynchronous operations.
- Lab 11 separately teaches and asks students to practise `Task.Run()`, manual `Thread` creation, and a race-condition counter protected with `lock`. Those standalone exercises are not all embedded in this integrated Stage 3 form.
- The project uses `ConcurrentDictionary`, `SemaphoreSlim`, and `Interlocked` for its actual shared network state. Do not add a `lock` around asynchronous network writes.
- The TCP application now implements the Lab 13 recommended broadcast flow, not only a direct echo/reply. It uses newline-delimited UTF-8 messages and sends each received line to all currently connected peers.

## Test status

### User-reported tests already observed in this conversation

| Test | Status | Result reported |
|---|---|---|
| Run grade analysis | Passed by user report | 104 records processed, average 76.31, progress reached 100% |
| Cancel grade analysis | Passed by user report | User pressed Cancel and the cancelled message appeared |
| Start TCP server | Passed by user report | Server listened on port 5055 |
| Two simultaneous local clients | Passed by user report | Both clients connected and were counted |
| Client message and server replies | Passed by user report | Server received the message and replied to both clients |
| Disconnect clients / stop server | Passed by user report | Connections returned to zero and server stopped |

### Still needs to be run on the user's Windows/SQL Server computer

- Rebuild the solution after these review changes.
- Send at least two separate messages over the same connected client sockets to demonstrate persistence and verify that every connected client receives each broadcast.
- Stop and restart the server on the same port.
- Test an unexpected client close and confirm the server count decreases.
- Test a failed connection (for example, a wrong port) and confirm the UI reports the error without crashing.
- Open Stage 3 from each main page and confirm the navigation entry works.
- Run the existing Students, Courses, Grades, and Reports pages and verify their existing CRUD/search/filter behavior.
- Optional: test a client on a second computer over a trusted LAN. A localhost test does not prove cross-device connectivity.

## Build and execution limitation

The review environment does not contain the .NET SDK or Windows Forms runtime and cannot connect to the user's SQL Server instance. Therefore, this package has **not** been compiled or interactively executed in this environment. Do not treat the pending tests above as passed until they are observed on the target Windows computer.
