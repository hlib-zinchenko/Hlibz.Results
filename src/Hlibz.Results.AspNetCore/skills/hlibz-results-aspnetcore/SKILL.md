---
name: hlibz-results-aspnetcore
description: Send Hlibz.Results results as HTTP responses with Hlibz.Results.AspNetCore. Use when adding or changing a minimal API endpoint or controller action that returns a Result, wiring its error responses in Program.cs, choosing success or error status codes, documenting an endpoint's errors, or publishing error codes.
---

# Hlibz.Results.AspNetCore

Declaring errors and error sets is the `hlibz-results` skill. If it isn't installed, read
`hlibz.results/<version>/skills/hlibz-results/SKILL.md` in the NuGet packages folder
(`dotnet nuget locals global-packages --list`).

## Convert every result

**A `Result` that reaches ASP.NET Core unconverted is sent as `200 OK`, failures included**, with a
body like `{"isSuccess":false,"error":{}}`. The build reports it (HRES008) for controller actions and
for endpoints mapped straight from `app`, but **not** for endpoints mapped on a route builder passed
in as a parameter, in an endpoint class, or behind a filter. `Ok(result)` has the same fault, even
under `WithResultResponses()`: never put a result in `Ok`, `Created` or `Accepted`. Check each endpoint you touch for
exactly one of these:

| Endpoint | Conversion |
|---|---|
| Minimal API | `.WithResultResponses()` on the endpoint or a route group above it; the handler returns the result as is |
| Minimal API returning `IResult` | `result.ToHttpResult()` in the handler, and `.ProducesErrorSet<TErrorSet>()` on the endpoint to document its errors |
| Controller action | Return `ActionResult<T>` with `result.ToActionResult()`; `WithResultResponses()` does nothing for controllers |

```csharp
using Hlibz.Results.AspNetCore;

RouteGroupBuilder cities = app.MapGroup("api/cities").WithResultResponses();

cities.MapGet("{id:guid}", (Guid id, CityService service) => service.Get(id));
cities.MapPost("", (CreateCity request, CityService service) => service.Create(request))
    .WithCreatedLocation<City>(city => $"/api/cities/{city.Id}");     // 201 + Location
cities.MapDelete("{id:guid}", (Guid id, CityService service) => service.Delete(id));
```

`WithResultResponses()` also documents each error of a `Result<T, TError>`, so an endpoint adds no
`Produces` for them. Errors of a plain `Result<T>` need `.Produces<ErrorResponse>(404)`.

To test an endpoint, make it fail: the status is the error's, and the body has its `code`.

```json
{ "message": "The city is used by user profiles.", "code": "cities_1002", "details": { "cityId": "1111…", "userCount": 2 } }
```

`details` is the error record's own data. A `ValidationFailed` has `validationErrors` instead, its
keys cased by the app's JSON naming policy.

## Wiring Program.cs

```csharp
using Hlibz.Results;                                // ErrorCodeCatalog
using Hlibz.Results.AspNetCore;

builder.Services.AddResultErrorResponses();         // options, and this body for the auth gate's 401/403
builder.Services.AddRequestErrorResponses();        // with the middleware below: unbindable requests
builder.Services.AddErrorCodeCatalog(ErrorCodeCatalog.ReferencedBy(typeof(Program).Assembly));
builder.Services.AddRateLimiter(limiter => limiter.UseErrorResponses());   // if it limits: 429 + Retry-After

app.UseRequestErrorResponses();                     // before the endpoints, inside request logging
app.MapErrorCodes();                                // GET api/error-codes
```

Without the `RequestErrorResponses` pair, a malformed body gets an empty `400` outside Development.
Middleware sends an error of its own with
`await context.Response.WriteErrorAsync(Result.Failure(new Unavailable()), cancellationToken)`.

## Status codes

An error's code follows its `ResultStatus`. To change one, change the mapping rather than the
endpoint:

```csharp
builder.Services.AddResultErrorResponses(options =>
{
    options.StatusCodes[ResultStatus.Invalid] = StatusCodes.Status422UnprocessableEntity;
    options.SuccessStatusCodes[HttpMethods.Delete] = StatusCodes.Status204NoContent;
});
```

Defaults: `Error` and `Invalid` 400, `Unavailable` 503, the rest the code of the same name. A success
is 200 unless set, the most specific winning: `.WithCreatedLocation<T>(…)` or
`ToCreatedHttpResult(…)`, then `.WithSuccessStatusCode(202)` on the endpoint, then on its group,
then `SuccessStatusCodes`. Controllers use `[SuccessStatusCode(201)]` or `ToCreatedActionResult(…)`.

## When the app already does it another way

- **`UseEnvelope = true`, `WithResultEnvelopes()` or `ToEnvelope…` in the app**: it wraps every body
  in an envelope. Use those in place of the plain ones on new endpoints too.
- **Native AOT** (a `JsonSerializerContext`): add each result type a handler returns, or its requests
  fail with `NotSupportedException`, and each error record with data, or its `details` go missing.
- **`ErrorCodesGenerateFiles` in the project file**: the build writes `error-codes.json`. Commit it
  along with the error you changed.

Envelopes, several catalogs and the rest: https://github.com/hlib-zinchenko/Hlibz.Results
