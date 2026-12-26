---
name: hlibz-results-mcp
description: Fail MCP tools with Hlibz.Results errors and guidance for the model, with Hlibz.Results.Mcp. Use when adding or changing an MCP server tool that runs an operation returning a Result, writing guidance for an error, failing a call from a tool filter, or when the MCP server doesn't start because an error has no guidance.
---

# Hlibz.Results.Mcp

Declaring errors and error sets is the `hlibz-results` skill. If it isn't installed, read
`hlibz.results/<version>/skills/hlibz-results/SKILL.md` in the NuGet packages folder
(`dotnet nuget locals global-packages --list`).

## Writing a tool

```csharp
using Hlibz.Results;
using Hlibz.Results.Mcp;

[McpServerTool(Name = "delete_city")]
[ToolErrors<DeleteCityError>]     // the error set of the result it unwraps
[ToolError<ValidationFailed>]     // each ambient error it can fail with
public static async Task<Unit> DeleteAsync(CityService cities, Guid cityId, CancellationToken cancellationToken) =>
    (await cities.DeleteAsync(cityId, cancellationToken)).ValueOrThrow();
```

1. **Unwrap the result**: return `T` and end with `ValueOrThrow()`, or `ThrowIfFailed()` for a plain
   `Result`. A tool that returns the `Result` itself would report every failure to the model as a
   success, so it fails the build (HRES008).
2. **Declare its errors** with the attributes above. An undeclared error still fails the call, but
   it's missing from the tool's `_meta` and its missing guidance goes unnoticed. In a server that
   registers tools with Hlibz.UseCases.Mcp's `WithUseCaseTools()`, the use case's errors are
   declared for you: leave the attributes out.
3. **Guide each error once**, for all tools, in `WithToolErrors`.
4. **Start the server.** It checks every declared error and names each one without guidance.

## Writing guidance

```csharp
using Hlibz.Results;       // ValidationFailed
using Hlibz.Results.Mcp;

builder.Services.AddMcpServer()
    .WithToolsFromAssembly()
    .WithToolErrors(errors => errors
        .Guide<CityNotFound>("No city has id {cityId}. Call list_cities to find its id.")
        .Guide<CityInUse>("{userCount} users live in the city. Ask the user whether to move them first.")
        .Guide<ValidationFailed>("Fix these arguments and call the tool again: {errors}"));
```

Guidance is what the model reads: say **what to do next**, naming your tools, or that retrying won't
help. The error's own message already says what failed.

- `{name}` is one of the error's properties, in camelCase; `{message}` is its message; a
  `ValidationFailed` has `{errors}`. Anything else in braces fails the build (HRES007), and there is
  no escape, so write a route such as `cities/ID` without them.
- An error a filter raises on any tool is declared once, beside its guidance:
  `.EveryToolCanFailWith<Forbidden>()`.

## Failing a call from a filter

Return `context.CreateToolError(new Forbidden())` from a call-tool filter. To log failures, set
`ToolErrorOptions.OnError`, which sees every one.

## CS0104: `Result` is ambiguous

`ModelContextProtocol.Protocol` has a `Result` too. In a file that needs both namespaces, add
`using Result = Hlibz.Results.Result;`. `Result<T>` isn't affected.
