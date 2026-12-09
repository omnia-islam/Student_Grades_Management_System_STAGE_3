# Manual GitHub update checklist

The Stage 3 networking feature now has a project-specific use:

1. In `Student_Grades_Management_System/StageThreeForm.cs`, the network tab and
   descriptions refer to TCP Grade Notifications. After a successful grade
   analysis, the app broadcasts a `GRADE_ANALYSIS_UPDATE` line to connected
   TCP clients when the server is running.
2. In `Student_Grades_Management_System/StageThreeNavigation.cs`, the sidebar
   label is `Grade Updates / TCP`.
3. In `README.md`, the networking section explains the grade-analysis update
   and how to demonstrate it.

No database schema, SQL query, CRUD operation, login behavior, or stored grade
record was changed. The notification contains only the total record count and
average score, not individual student data.

After copying these changes into GitHub, open the solution in Visual Studio
on Windows, rebuild, then test: start server -> connect two clients -> run
grade analysis -> confirm both clients receive `GRADE_ANALYSIS_UPDATE`.
Also test normal disconnect and server stop/restart. Do not claim the tests
passed until you run them on your Windows/SQL Server setup.
