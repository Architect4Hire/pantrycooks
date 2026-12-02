using System.Diagnostics.CodeAnalysis;

namespace PantryCooks.BuildingBlocks.Results;

/// <summary>
/// The outcome of an operation with no value: success, or one <see cref="OperationError"/>.
/// </summary>
public sealed class OperationResult
{
    private OperationResult(OperationError? error) => Error = error;

    public static OperationResult Success { get; } = new(null);

    public OperationError? Error { get; }

    [MemberNotNullWhen(false, nameof(Error))]
    public bool Succeeded => Error is null;

    public static OperationResult Failure(OperationError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new OperationResult(error);
    }

    public static implicit operator OperationResult(OperationError error) => Failure(error);
}

/// <summary>
/// The outcome of an operation that produces a value: the value, or one <see cref="OperationError"/>. Facades
/// return this rather than throwing for anything the caller can be told about.
/// </summary>
public sealed class OperationResult<T>
{
    private OperationResult(T? value, OperationError? error)
    {
        Value = value;
        Error = error;
    }

    public T? Value { get; }

    public OperationError? Error { get; }

    [MemberNotNullWhen(true, nameof(Value))]
    [MemberNotNullWhen(false, nameof(Error))]
    public bool Succeeded => Error is null;

    public static OperationResult<T> Success(T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new OperationResult<T>(value, null);
    }

    public static OperationResult<T> Failure(OperationError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new OperationResult<T>(default, error);
    }

    public static implicit operator OperationResult<T>(T value) => Success(value);

    public static implicit operator OperationResult<T>(OperationError error) => Failure(error);
}
