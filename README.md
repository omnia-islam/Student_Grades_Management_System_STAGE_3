# Student Grades Management System

A Windows Forms desktop application built with C# and .NET 9, using SQL Server.

## Requirements

- Windows
- Visual Studio 2022 with the **.NET desktop development** workload
- .NET 9 SDK
- SQL Server
- SQL Server Management Studio (SSMS)

## Project Setup

1. Clone or download this repository.
2. Open `Student_Grades_Management_System.slnx` in Visual Studio.
3. In SQL Server Management Studio, open and execute:

   `Student_Grades_Management_System/Database/StudentGradesDB_Setup.sql`

   The exact relative path may differ depending on the repository folder structure.

4. Configure the SQL Server instance:
   - Set the Windows environment variable `STUDENT_GRADES_SQL_SERVER` to your SQL Server instance name.
   - Example: `localhost\SQLEXPRESS`.
   - If the environment variable is not set, the application uses its configured default SQL Server instance: `DESKTOP-86VJV2K\SQLEXPRESS01`.
   - Restart Visual Studio after setting the environment variable.

5. Restore NuGet packages:
   - Right-click the solution in Visual Studio.
   - Select **Restore NuGet Packages**.

6. Select **Build > Rebuild Solution**.
7. Press **F5** to run the application.

## Demo Login

See [`LOGIN_CREDENTIALS.txt`](LOGIN_CREDENTIALS.txt) for the demo login credentials.

These credentials are for demonstration purposes only. Do not use them in a real system.

## Troubleshooting

- If Visual Studio reports that `project.assets.json` is missing, restore NuGet packages and rebuild the solution.
- If the application cannot connect to SQL Server, verify that SQL Server is installed and that `STUDENT_GRADES_SQL_SERVER` contains the correct instance name.
- Make sure the SQL setup script completed successfully before launching the application.
- Ensure that the required .NET 9 SDK and Windows Desktop workload are installed.

## Repository Notes

Build output and local Visual Studio files should not be committed to the repository.

Examples of files and folders to exclude:

- `bin/`
- `obj/`
- `.vs/`
- `*.user`

## Database Setup and Portability

### New Database

1. Open `Student_Grades_Management_System/Database/StudentGradesDB_Setup.sql` in SQL Server Management Studio.
2. Execute the script.
3. The script creates the database, tables, sample records, and grade audit table.

**Important:** The setup script intentionally stops if the project tables already exist. Do not execute it against an existing project database.

### Existing Database

If `StudentGradesDB` already exists:

1. Back up the database first.
2. Do not rerun the fresh database setup script.
3. Run the appropriate migration script only when required.

Available migration scripts:

- `GradeAudit_Migration.sql`: Adds the grade audit table without deleting existing records.
- `GradeRules_Migration.sql`: Recalculates existing `LetterGrade` and `Status` values based on the stored `Score`.

The grading migration does not insert or delete grade records or change `GradeID`, `StudentID`, `CourseID`, or `Score`.

### Running the Application

1. The application uses Windows Integrated Security.
2. Set `STUDENT_GRADES_SQL_SERVER` to the local SQL Server instance name when running on another computer.
3. Open `Student_Grades_Management_System.slnx` in Visual Studio 2022.
4. Restore NuGet packages, rebuild the solution, and run the application.

### Grades Management

The Grades page supports:

- Add grades.
- Edit grades.
- Delete grades.
- Search grades.
- Filter grades by course.

Grade database operations use parameterized SQL commands.

Grade changes and their corresponding audit entries are handled within the same SQL transaction. If an operation fails, the related changes are rolled back.

Student and course lookup lists in the grade editor use a disconnected `DataSet` filled through `SqlDataAdapter`.

## Final Verification Checklist

Before submission, verify the following:

- [ ] The SQL Server instance name is correct.
- [ ] The `StudentGradesDB` database exists.
- [ ] The application opens successfully.
- [ ] Adding a grade works correctly.
- [ ] Newly added grades appear in the grid and remain after restarting the application.
- [ ] Editing a grade updates the score, letter grade, and pass/fail status.
- [ ] Deleting a grade removes it from the grid while preserving its audit entry in `dbo.GradeAudit`.
- [ ] Adding a second grade for the same student/course pair is rejected by the unique constraint with a clear error.
- [ ] Course filtering and search work together.
- [ ] Student and course selection work correctly.
- [ ] Scores at both ends of the allowed range (0 and 100) are handled correctly.
- [ ] Transaction rollback is tested using a disposable test database only.

For a safe test of transaction rollback, follow [`ROLLBACK_TEST_GUIDE.md`](ROLLBACK_TEST_GUIDE.md).

Never force database errors against the original database or production data.

## Grading Policy

The project uses one consistent default grading scale because no institution-specific grading scale was supplied.

| Score | Letter Grade | Result |
|---|---|---|
| 95–100 | A+ | Passed |
| 90–94.99 | A | Passed |
| 85–89.99 | B+ | Passed |
| 80–84.99 | B | Passed |
| 75–79.99 | C+ | Passed |
| 70–74.99 | C | Passed |
| 50–69.99 | D | Passed |
| Below 50 | F | Failed |

The passing threshold is 50.

### GPA Point Conversion

| Score | GPA Points |
|---|---|
| 90 and above | 4.0 |
| 85 and above | 3.7 |
| 80 and above | 3.3 |
| 75 and above | 3.0 |
| 70 and above | 2.7 |
| 65 and above | 2.4 |
| 60 and above | 2.0 |
| 50 and above | 1.0 |
| Below 50 | 0.0 |

This grading scale is a project default, not an official university grading regulation.

The application calculates the displayed letter grade and pass/fail status from each score to maintain consistency across screens and reports.

The fresh database setup script normalizes the sample records using the same grading policy. For an existing database, use `GradeRules_Migration.sql` when an update to existing grading labels is required.

## CS312 Stage 3 — Async Processing and TCP Grade Notifications

Stage 3 is integrated into the existing Student Grades Management System.

The **Async / TCP Grade Notifications** navigation entry is available from:

- Dashboard
- Students
- Courses
- Grades
- Reports

Stage 3 adds asynchronous processing, multithreading demonstrations, and TCP network communication functionality to the existing application.

### 1. Asynchronous Grade Analysis

The application provides an asynchronous grade analysis feature that reads actual records from `dbo.Grades` in the existing `StudentGradesDB` database.

Main features:

- Uses asynchronous SqlClient connection, command, and reader operations.
- Reads actual grade records from SQL Server.
- Uses `IProgress<T>` and `Progress<T>` to report processing progress.
- Displays processed records and percentage through a ProgressBar and status label.
- Supports cancellation using `CancellationTokenSource` and `CancellationToken`.
- Calculates and displays the average score.
- Displays the number of processed records.

The analysis is read-only and does not modify database records.

### 2. TCP Client and Server Chat

The project includes TCP Client and TCP Server functionality integrated into the application.

Main features:

- Default TCP port: `5055`.
- The port can be changed before starting the server.
- The server listens on all local network interfaces.
- The client accepts an IP address or hostname.
- Supports localhost and LAN connections.
- Repeated **Connect Client** clicks create separate live TCP connections.
- Multiple independent application instances can also connect.
- Each accepted client is handled independently.
- Uses UTF-8 encoding for message transmission.
- Uses newline-delimited message framing to identify message boundaries.
- Messages receive a server acknowledgement.
- Uses a per-connection `SemaphoreSlim` gate to serialize network writes.
- Displays connection status, client counts, messages, timestamps, disconnects, and network errors in Chat History.

The TCP connection remains available for exchanging multiple messages until the client disconnects or the connection is closed.

### 3. Network Error Handling and Resource Management

The application includes connection management and cleanup functionality.

- Handles network exceptions.
- Detects disconnected clients.
- Removes disconnected clients from the active connection collection.
- Disposes network resources when connections end.
- Uses cancellation tokens to stop asynchronous operations.
- Tracks background tasks and connection-related operations.
- Performs cleanup when the server or application is stopped.

### 4. Stage 3 Testing

See [`STAGE3_TEST_GUIDE.md`](STAGE3_TEST_GUIDE.md) for:

- Local multi-client testing.
- Independent-process testing.
- Optional cross-device network testing.
- Server and client connection testing.
- The CS312 Stage 3 demonstration checklist.

### Verification Status

The supplied source package was inspected and updated. However, a Windows .NET 9 build, interactive Windows Forms test, database analysis run, and live TCP test were not executed in the editing environment because the required .NET SDK, Windows Forms runtime, and access to the user's SQL Server instance were unavailable.

Therefore, the project must be rebuilt and tested on the target Windows environment before final submission.

## CS312 Lab 11 — Multithreading and Async Processing

### Why Does the UI Freeze?

In a Windows Forms application, the UI thread handles:

- Button clicks.
- Screen updates.
- User input.
- Other interface events.

When a long-running operation runs directly on the UI thread, the application cannot process other interface events until the operation finishes.

As a result, the application may temporarily stop responding.

The **Freeze Demo** demonstrates this behavior by intentionally blocking the UI thread.

### How Does the Solution Keep the UI Responsive?

The responsive-work demonstration uses `Task.Run` to execute long-running work in the background.

This allows the UI thread to remain responsive while the background operation is running.

The application demonstrates:

- Background task execution.
- Progress reporting through the ProgressBar and status label.
- Cancellation using `CancellationTokenSource` and `CancellationToken`.

### Race Condition and Lock

The Race Condition Demo runs concurrent operations that update a shared counter without synchronization.

Some increments may be lost because multiple threads can access and modify the same shared variable concurrently.

This can cause the actual result to be lower than the expected result.

The Safe Counter Demo uses the C# `lock` statement to protect the shared counter.

This ensures that only one thread at a time can execute the protected section, preventing simultaneous updates and ensuring that the actual result matches the expected result.

### Required Screenshots

Include the following screenshots in a folder named `screenshots` in the repository:

1. `01-Freeze-Demo-Explanation.png`
2. `02-Work-Running-With-Progress.png`
3. `03-Cancelled-Operation.png`
4. `04-Unsafe-Counter-Result.png`
5. `05-Safe-Counter-Result.png`

Recommended folder structure:

```text
Student_Grades_Management_System/
│
├── screenshots/
│   ├── 01-Freeze-Demo-Explanation.png
│   ├── 02-Work-Running-With-Progress.png
│   ├── 03-Cancelled-Operation.png
│   ├── 04-Unsafe-Counter-Result.png
│   └── 05-Safe-Counter-Result.png
│
├── Database/
├── ...
├── Student_Grades_Management_System.slnx
└── README.md
```

## Submission

### GitHub Repository Submission

- Upload the latest complete version of the project to the team's GitHub repository.
- The repository must include all previous project stages and the complete Stage 3 implementation.
- Include the source code for both TCP Client and TCP Server functionality.
- Include the required project files, database scripts, documentation, and Lab 11 screenshots.
- Ensure that the repository contains the latest working version of the project.
- Each team member must individually submit the GitHub repository link through the E-learning platform, according to the instructor's announcement.

### Final Submission Requirements

Before submitting the repository link, make sure:

- [ ] All project stages are included.
- [ ] The application builds successfully on the target Windows environment.
- [ ] Database functionality works correctly.
- [ ] Async processing and cancellation work.
- [ ] Progress reporting works.
- [ ] Multithreading demonstrations are available.
- [ ] TCP Server and TCP Client are included.
- [ ] At least two clients can connect simultaneously.
- [ ] Messages can be exchanged and acknowledged.
- [ ] Network disconnection and cleanup are handled correctly.
- [ ] Required screenshots are included in the `screenshots` folder.
- [ ] README and supporting documentation are included.
- [ ] The latest GitHub repository link is submitted individually through E-learning.

If the instructor separately requires a ZIP archive under the original Lab 11 submission instructions, prepare that archive as well. The GitHub repository link submission required by the latest Stage 3 announcement must still be completed.

---

**Project:** Student Grades Management System  
**Course:** CS312  
**Stage:** Stage 3 — Multithreading, Asynchronous Programming and Network Application Development


## Student-grades-related TCP notification

The TCP feature is connected to the actual grade-analysis workflow. When the
staff member runs the asynchronous grade analysis while the TCP server is
running, the server sends connected clients a line in this format:

`GRADE_ANALYSIS_UPDATE | Records: <count> | Average: <average>`

This is a read-only summary notification. It does not expose individual
student records, change database data, or add a payment/other external service.
To demonstrate it, start the server, connect one or more clients, run Grade
Analysis, and show the notification arriving in the connected client windows.
