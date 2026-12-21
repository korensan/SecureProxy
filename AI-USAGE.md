# AI usage

Tools used:

- Cursor (Grok) — helped scaffold the .NET project, write Entity Framework models, the execute pipeline, tests, and these notes.
- .NET templates and `dotnet ef` — created the Web API project, test project, and SQL Server migration.

What I did myself:

- Chose the design: two classes (controller + service), read config from SQL every time, no proxy retry, fail closed, audit write before forward.
- Reviewed the generated code and the test names against the assignment list.
-

What AI was not used for:

- Running this against a live production system.
