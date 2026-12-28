namespace OdmNx.Host.Application.Contracts;

/// <summary>
/// 应用层无值结果：成功或携带一个 <see cref="ApplicationError"/> 失败。
/// </summary>
public readonly record struct Result
{
    /// <summary>是否成功。</summary>
    public bool IsSuccess { get; init; }

    /// <summary>失败时的错误对象；成功时为 null。</summary>
    public ApplicationError? Error { get; init; }

    /// <summary>是否失败。</summary>
    public bool IsFailure => !IsSuccess;

    /// <summary>创建成功结果。</summary>
    public static Result Ok() => new() { IsSuccess = true };

    /// <summary>使用错误码与消息创建失败结果。</summary>
    public static Result Fail(
        string code,
        string message,
        IReadOnlyList<string>? details = null)
        => new()
        {
            IsSuccess = false,
            Error = new ApplicationError(code, message, details)
        };

    /// <summary>使用已有错误对象创建失败结果。</summary>
    public static Result Fail(ApplicationError error)
        => new()
        {
            IsSuccess = false,
            Error = error ?? throw new ArgumentNullException(nameof(error))
        };
}

/// <summary>
/// 应用层带值结果：成功携带值，失败携带 <see cref="ApplicationError"/>。
/// </summary>
/// <typeparam name="T">成功时的结果类型。</typeparam>
public readonly record struct Result<T>
{
    /// <summary>是否成功。</summary>
    public bool IsSuccess { get; init; }

    /// <summary>成功时的结果值。</summary>
    public T? Value { get; init; }

    /// <summary>失败时的错误对象；成功时为 null。</summary>
    public ApplicationError? Error { get; init; }

    /// <summary>是否失败。</summary>
    public bool IsFailure => !IsSuccess;

    /// <summary>创建成功结果。</summary>
    public static Result<T> Ok(T value) => new() { IsSuccess = true, Value = value };

    /// <summary>使用错误码与消息创建失败结果。</summary>
    public static Result<T> Fail(
        string code,
        string message,
        IReadOnlyList<string>? details = null)
        => new()
        {
            IsSuccess = false,
            Error = new ApplicationError(code, message, details)
        };

    /// <summary>使用已有错误对象创建失败结果。</summary>
    public static Result<T> Fail(ApplicationError error)
        => new()
        {
            IsSuccess = false,
            Error = error ?? throw new ArgumentNullException(nameof(error))
        };

    /// <summary>
    /// 成功时映射结果值，失败时保留原错误。
    /// </summary>
    public Result<TNew> Map<TNew>(Func<T, TNew> mapper)
    {
        ArgumentNullException.ThrowIfNull(mapper);
        return IsSuccess
            ? Result<TNew>.Ok(mapper(Value!))
            : Result<TNew>.Fail(Error!);
    }
}
