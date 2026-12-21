# AI usage

Tools used:

- Cursor — for the first project files, Entity Framework models, the execute pipeline, tests, and these notes.
- .NET templates and `dotnet ef` — for the Web API project, test project, and SQL Server migration.

How they were used:

- To write and edit code faster. I still chose the design and reviewed what went into the repo.

Design choices:

- Controller and service split
- Read config from SQL on every request
- No proxy retry
- Fail closed
- Audit write before forward

I am responsible for the submitted solution.
