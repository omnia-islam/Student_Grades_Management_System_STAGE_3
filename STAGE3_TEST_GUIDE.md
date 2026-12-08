# Stage 3 Test Guide — Student Grades Management System

This guide covers the real asynchronous database analysis and TCP chat implementation in this project.

## 1. Prerequisites

- Windows 10/11.
- .NET 9 SDK and Visual Studio with the **.NET desktop development** workload.
- SQL Server with the existing `StudentGradesDB` database.
- The Windows account running the application must have permission to read `dbo.Grades`.
- Restore NuGet packages before building.

Do not run the fresh database setup script against a database that already contains project data. See the main README for the existing-database migration guidance.

## 2. Build and launch

1. Open `Student_Grades_Management_System.slnx` in Visual Studio.
2. Restore NuGet packages.
3. Select **Build → Rebuild Solution**.
4. Press **F5** and sign in using the project's configured login account.
5. Open **Async / TCP Chat** from the Dashboard, Students, Courses, Grades, or Reports sidebar.

## 3. Async Grade Analysis

1. Confirm SQL Server is running and `STUDENT_GRADES_SQL_SERVER` points to the correct SQL Server instance.
2. Open the **Async Processing** tab.
3. Select **Run Grade Analysis**.
4. Observe the progress bar, percentage, and processed/total record count.
5. When it completes, verify that the result shows the number of rows read and the average score.
6. To test cancellation, start the operation and press **Cancel** while it is running. A small database may finish before cancellation can be observed; use a disposable test database with a larger grade table if necessary.
7. Disconnect SQL Server or configure an invalid server name in a test environment and repeat to verify that the error is reported without crashing the form.

Implementation notes:
- Database connection, command execution, and row reads use asynchronous SqlClient APIs.
- `CancellationToken` is passed to database operations and checked while rows are read.
- `Progress<T>` reports processed rows and percentage back through the WinForms synchronization context.
- The average calculation is performed separately from the UI thread.
- The analysis is read-only; it does not modify grade records.

## 4. TCP Server start/stop

1. Open the **TCP Client / Server Chat** tab.
2. Keep Port set to `5055` (or choose an unused port from `1` to `65535`).
3. Press **Start TCP Server**.
4. Verify that the status changes to **Running** and the chat history records the listening port.
5. Press **Stop Server**.
6. Verify that the status changes to **Stopped**, the connected-client count returns to zero, and the history records that active server-side connections were closed.
7. Start it again to verify that the port can be rebound after shutdown.

The server binds to `IPAddress.Any`, so it listens on the computer's available network interfaces. Choose a port that is not already in use.

## 5. Two real simultaneous TCP clients on one computer

The app's **Connect Client** action creates a new `TcpClient` each time; it does not fake the connection count.

1. Run the application and open Stage 3.
2. Start the server on port `5055`.
3. In the same Stage 3 window, leave Server IP as `127.0.0.1` and press **Connect Client** twice.
4. Verify that **Local client connections** becomes `2` and **Connected clients** on the server becomes `2`.
5. Send a message. The application sends it through one active client connection.
6. Verify that the server logs the sender and broadcasts the formatted line to every connected client. Both local client connections should display the same broadcast.
7. Send another message to verify that the connections are persistent rather than one connection per message.
8. Press **Disconnect Clients** and verify that both server-side sessions close and the count returns to zero.

## 6. Independent client processes

To demonstrate independent clients rather than multiple sockets owned by one form:

1. Launch two separate instances of the built application.
2. In Instance A, open Stage 3 and start the server on port `5055`.
3. In Instances B and C, open Stage 3, enter `127.0.0.1` as Server IP and `5055` as Port, then press **Connect Client** once in each instance.
4. Confirm Instance A reports two connected clients.
5. Send a message from Instance B and then Instance C. Confirm each message appears in Instance A's server history and each client receives the server acknowledgement.
6. Close one client instance unexpectedly. Confirm the server reports that client's disconnect and the count decreases.
7. Send from the remaining client, then disconnect it normally and stop the server.

If launching a second application instance is prevented by the login/session configuration, build the application and launch its executable twice from the output directory. The project does not enforce a single-instance mutex.

## 7. Client on another computer

1. Connect both computers to a network where they can reach each other.
2. On the server computer, run the application, start the server on the chosen port, and identify the server computer's LAN IPv4 address (for example, using `ipconfig`).
3. Allow inbound TCP traffic for that port in Windows Defender Firewall on the server computer. Apply the rule only to the appropriate trusted network profile.
4. On the client computer, run the application and open Stage 3.
5. Enter the server computer's LAN IPv4 address in **Server IP**, enter the same port, and press **Connect Client**.
6. Verify the server's client count, send a message, and verify the reply.

A successful localhost test does not prove that two separate computers can communicate. Cross-device connectivity depends on routing, firewall rules, network isolation, and the selected port. It must be tested on the actual network before claiming it works.

## 8. Protocol and synchronization

- Messages are UTF-8 encoded and newline-delimited (`\n`), so each complete line is one message.
- `StreamReader.ReadLineAsync` handles partial TCP reads and preserves message boundaries.
- Each connection is persistent until a disconnect, server stop, or application close.
- Each peer has a `SemaphoreSlim` write gate so concurrent writes on the same stream cannot interleave.
- The server snapshots the connected-peer collection and broadcasts each received line to all peers without holding a collection lock during network I/O.
- Multiple accepted clients are tracked independently in a `ConcurrentDictionary`.
- Socket reads/writes are asynchronous; chat log and status updates are marshalled to the WinForms UI thread.
- Unexpected disconnects and socket errors are reported in Chat History.

A newline is reserved as the message delimiter; send one line per message.

## 9. What to record during the CS312 demonstration

Record the actual observed results for:
- Server start and stop.
- Two simultaneous connected TCP clients.
- Client-to-server messages and server-to-client replies.
- Persistent connection across multiple messages.
- Normal disconnect and unexpected client termination.
- Grade analysis progress, final processed count and average.
- Cancellation and database error handling.

Do not mark an item as passed unless you observed it on the target Windows/SQL Server environment.
