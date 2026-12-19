namespace Hlibz.Results;

/// <summary>
/// The outcome of an operation. Every status but <see cref="Success"/> is a failure, and is what an <see cref="Error"/>'s
/// <see cref="ErrorAttribute"/> says failed.
/// </summary>
public enum ResultStatus
{
    /// <summary>
    /// The operation succeeded.
    /// </summary>
    Success = 0,

    /// <summary>
    /// The request was rejected: a broken business rule or another bad request (HTTP 400 by
    /// default).
    /// </summary>
    Error,

    /// <summary>
    /// The request's input failed validation (<see cref="ValidationFailed"/>, with the messages) (HTTP 400 by default, 422 for APIs that tell
    /// validation apart).
    /// </summary>
    Invalid,

    /// <summary>
    /// What the request refers to doesn't exist, or isn't visible to the caller (HTTP 404).
    /// </summary>
    NotFound,

    /// <summary>
    /// The caller isn't authenticated, or their credentials were rejected (HTTP 401).
    /// </summary>
    Unauthorized,

    /// <summary>
    /// The caller is authenticated but not allowed to do this (HTTP 403).
    /// </summary>
    Forbidden,

    /// <summary>
    /// The request conflicts with the current state, e.g. a concurrent change or a duplicate
    /// (HTTP 409).
    /// </summary>
    Conflict,

    /// <summary>
    /// Something the operation depends on is temporarily unavailable, e.g. an external service is
    /// down; the caller may retry later (HTTP 503). See also <see cref="BadGateway"/> and
    /// <see cref="GatewayTimeout"/>.
    /// </summary>
    Unavailable,

    /// <summary>
    /// The caller sent too many requests, e.g. a rate limit turned this one away; it may retry
    /// later (HTTP 429).
    /// </summary>
    TooManyRequests,

    /// <summary>
    /// The caller's plan, subscription or quota doesn't allow this, e.g. a free tier's limit is
    /// reached or a feature is paid-only; upgrading would, retrying won't (HTTP 402).
    /// </summary>
    PaymentRequired,

    /// <summary>
    /// What the request refers to existed but is gone for good, e.g. an expired invite or a
    /// deleted resource; unlike <see cref="NotFound"/>, the caller should stop asking for it
    /// (HTTP 410).
    /// </summary>
    Gone,

    /// <summary>
    /// A condition the caller set on the request doesn't hold, e.g. an <c>If-Match</c> ETag that
    /// no longer matches; the caller may reload and retry (HTTP 412).
    /// </summary>
    PreconditionFailed,

    /// <summary>
    /// What the request refers to is locked for now, e.g. while it is being processed or while an
    /// account is frozen; the caller may retry once it is released (HTTP 423).
    /// </summary>
    Locked,

    /// <summary>
    /// Something the operation depends on answered, but with a failure or a response it couldn't
    /// use, e.g. an external API's error or malformed data; the caller may retry later
    /// (HTTP 502).
    /// </summary>
    BadGateway,

    /// <summary>
    /// Something the operation depends on didn't answer in time; the caller may retry later
    /// (HTTP 504).
    /// </summary>
    GatewayTimeout,
}
