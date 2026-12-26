---
name: hlibz-results
description: Return expected failures as typed errors with Hlibz.Results (Result, Result<T>, Result<T, TError>, [Error] records, union error sets). Use when writing or changing an operation that can fail, adding an error to one, handling a failed result, or fixing an HRES001 to HRES007 build error.
---

# Hlibz.Results

An expected failure is a record the operation **returns**; exceptions are left for bugs. Each
operation declares the errors it returns as a C# 15 `union`, its **error set**.

```csharp
using Hlibz.Results;

[Error("cities_1001", ResultStatus.NotFound, "There's no city with this id.")]
public sealed record CityNotFound(Guid CityId) : Error;

[Error("cities_1002", ResultStatus.Conflict, "The city is used by user profiles.")]
public sealed record CityInUse(Guid CityId, int UserCount) : Error;

public union GetCityError(CityNotFound);
public union DeleteCityError(CityNotFound, CityInUse);

public Result<Unit, DeleteCityError> Delete(Guid id)
{
    Result<City, GetCityError> found = Get(id);
    if (found.IsFailure)
    {
        return found.Error;                   // a smaller set's error passes into a larger one
    }

    int users = CountUsersOf(id);
    if (users > 0)
    {
        return new CityInUse(id, users);      // errors convert to a failed result
    }

    Remove(id);
    return Unit.Value;                        // values convert to a successful one
}
```

## Adding an error

1. **Reuse before declaring.** Search the solution for `[Error(`: the failure may exist already,
   and a new code follows the numbering in use. A code is unique across the app, and clients branch
   on it, so a released one keeps its meaning.
2. **Declare the record** with the data a client needs to act on it: ids, limits, counts. All of it
   is sent to clients. To word the message from that data, override
   `protected override string FormatMessage(string message)`.
3. **Pick the `ResultStatus` by what failed**, and leave HTTP codes to the HTTP layer: `Error` (a
   broken business rule), `Invalid`, `NotFound`, `Unauthorized`, `Forbidden`, `Conflict`,
   `Unavailable`, `TooManyRequests`, `PaymentRequired`, `Gone`, `PreconditionFailed`, `Locked`,
   `BadGateway`, `GatewayTimeout`.
4. **Add it to the set of every operation that returns it**, callers that pass it on included.
5. **Handle it wherever a set it joined is switched on.** Those switches have no `_` arm, so the
   compiler names each one missing the new case, but as warning CS8509: build and look for it.
6. **If the solution uses Hlibz.Results.Mcp**, give the error guidance in `WithToolErrors`. The
   server doesn't start while a tool's error has none.

## Choosing the result type

| Return | When |
|---|---|
| `Result<T, TError>` | The default: a value, or `Unit` for none, and the errors it declares |
| `Result<T>`, `Result` | It fails only with ambient errors, or passes on errors it can't know |

## Ambient errors

`ValidationFailed`, `Unauthorized`, `Forbidden`, `ConcurrencyConflict`, `RateLimited` and
`Unavailable` ship with the package. Every result accepts them, so return them directly and keep
them out of error sets (HRES004).

```csharp
return new ValidationFailed(new Dictionary<string, string[]>
{
    [nameof(CreateCity.Name)] = ["A city needs a name."],   // C# property paths: Items[0].Price
});
```

## Reading a result

`IsSuccess` and `IsFailure` tell the compiler which of `Value` and `Error` is set, so neither needs
`!`. `DeclaredError` is null on success **and** for an ambient error:

```csharp
string text = deleted.DeclaredError switch
{
    CityNotFound => "No such city.",
    CityInUse inUse => $"Used by {inUse.UserCount} profiles.",
    null => deleted.IsSuccess ? "Deleted." : deleted.Error.Message,
};
```

`Map`, `MapAsync`, `Bind` and `BindAsync` chain steps. They, the conversions and
`Success`/`Failure` are the whole API: there is no `Match`, `Result.NotFound(...)` or `Result.Fail`.

## When it doesn't compile, or throws

- **CS0266, returning an interface** (`IReadOnlyList<City>` as `Result<IReadOnlyList<City>>`): C#
  has no conversions from interfaces. Write `Result<IReadOnlyList<City>>.Success(cities)`.
- **CS0029, returning a whole result with another set**: return its `.Error`, or continue with
  `Bind`. The larger set lists every error of the smaller one.
- **HRES005**: the error isn't in the operation's set. Add it to the union.
- **HRES003**: two errors in the assembly share a code.
- **`ArgumentException` at runtime**: an error held as plain `Error` (from a `Result<T>`, say) isn't
  in the set it was returned into, which the build can't see. Give its source an error set.
