namespace ForPost.Common;

/// <summary>
/// A domain failure: an HTTP-style status code and a human message.
/// </summary>
public sealed record Error(int Code, string Message);

/// <summary>
/// Outcome of a domain operation. Expected failures travel as values, not
/// exceptions; each transport (REST, MCP) translates an Error once, at its
/// edge.
/// </summary>
public sealed class Result<T>
{
    private Result(T? value, Error? error)
    {
        Value = value;
        Error = error;
    }

    public T? Value { get; }

    public Error? Error { get; }

    public bool IsSuccess => Error is null;

    public static Result<T> Success(T value) => new(value, null);

    public static Result<T> Failure(int code, string message) =>
        new(default, new Error(code, message));

    public static implicit operator Result<T>(T value) => Success(value);

    public static implicit operator Result<T>(Error error) =>
        new(default, error);
}
