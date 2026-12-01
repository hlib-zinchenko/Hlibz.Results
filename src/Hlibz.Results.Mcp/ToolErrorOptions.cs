namespace Hlibz.Results.Mcp;

/// <summary>
/// How tool errors go out: the guidance for each error, and the JSON their details are written
/// with. Set through <see cref="McpServerBuilderToolErrorExtensions.WithToolErrors"/>.
/// </summary>
/// <remarks>
/// An error's <see cref="Error.Message"/> says what failed, for logs; its guidance says what to do
/// next, in terms of the server's tools, for the model. <c>{name}</c> placeholders are the error's
/// details as they go out (<see cref="SerializerOptions"/>' names: <c>{todoListId}</c>); a
/// <see cref="ValidationFailed"/>'s one detail is <c>{errors}</c>, written as
/// <c>key: message; key: message</c>. <c>{message}</c> is the error's own
/// <see cref="Error.Message"/>, as its <c>FormatMessage</c> words it (a detail of that name wins).
/// </remarks>
public sealed class ToolErrorOptions
{
    /// <summary>
    /// The <c>_meta</c> key each tool lists its errors under: an array of
    /// <c>{ "code", "description", "guidance"? }</c>, the description being the error's
    /// <see cref="ErrorAttribute">declared</see> message. Hlibz.McpDocs.AspNetCore reads the same key.
    /// </summary>
    public const string MetaKey = "hlibz/errors";

    private readonly Dictionary<Type, string> _guidance = [];

    private readonly List<(Type Error, Func<McpServerTool, bool>? When)> _everyTool = [];

    /// <summary>Gets the guidance templates, by error type.</summary>
    public IReadOnlyDictionary<Type, string> Guidance => _guidance;

    /// <summary>
    /// Gets or sets a value indicating whether every error a tool declares needs guidance: when
    /// set (the default), the server doesn't start while one has none. Without guidance an error
    /// goes out with its message.
    /// </summary>
    public bool RequireGuidance { get; set; } = true;

    /// <summary>
    /// Gets or sets the JSON options errors' details are written with: by default the MCP SDK's
    /// (<see cref="McpJsonUtilities.DefaultOptions"/>, camelCase), as tools' own results. Under
    /// Native AOT, an error type these options can't write goes out without details. A
    /// <see cref="ValidationFailed"/>'s keys are converted with its naming policy, segment by
    /// segment (<c>items[0].unitPrice</c>).
    /// </summary>
    public JsonSerializerOptions SerializerOptions { get; set; } = McpJsonUtilities.DefaultOptions;

    /// <summary>
    /// Gets or sets what runs each time a call ends in a tool error, with the call, the error and
    /// the result sent: a tool's <see cref="ToolErrorException"/>, or a filter's
    /// <see cref="ToolErrorContextExtensions.CreateToolError"/>, wherever that filter is
    /// registered. For logging.
    /// </summary>
    public Action<RequestContext<CallToolRequestParams>, Error, CallToolResult>? OnError { get; set; }

    /// <summary>Sets the guidance for <typeparamref name="TError"/>, replacing any it had.</summary>
    /// <typeparam name="TError">The error.</typeparam>
    /// <param name="guidance">What a model should do about it, with the error's details as
    /// <c>{name}</c> placeholders, and its message as <c>{message}</c>.</param>
    /// <returns>These options, for chaining.</returns>
    public ToolErrorOptions Guide<TError>(string guidance)
        where TError : Error
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(guidance);
        _guidance[typeof(TError)] = guidance;
        return this;
    }

    /// <summary>
    /// Lists <typeparamref name="TError"/> on every tool, or on those <paramref name="when"/>
    /// picks: an error a call-tool filter fails calls with
    /// (<see cref="ToolErrorContextExtensions.CreateToolError"/>), such as a permission gate's
    /// <see cref="Forbidden"/>, which no tool declares. It follows the tool's declared errors and
    /// its <see cref="IToolErrorSource"/>s' ones, listed once, and needs guidance like them.
    /// </summary>
    /// <typeparam name="TError">The error.</typeparam>
    /// <param name="when">Picks the tools that can fail with it; every tool when
    /// <see langword="null"/>.</param>
    /// <returns>These options, for chaining.</returns>
    public ToolErrorOptions EveryToolCanFailWith<TError>(Func<McpServerTool, bool>? when = null)
        where TError : Error
    {
        _everyTool.Add((typeof(TError), when));
        return this;
    }

    /// <summary>Gets the errors <see cref="EveryToolCanFailWith{TError}"/> lists on a tool.</summary>
    /// <param name="tool">The tool.</param>
    /// <returns>Its errors, in the order they were added.</returns>
    internal IEnumerable<Type> EveryToolErrorsOf(McpServerTool tool) =>
        _everyTool.Where(entry => entry.When?.Invoke(tool) ?? true).Select(static entry => entry.Error);
}
