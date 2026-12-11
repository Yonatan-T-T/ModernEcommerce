namespace LuminaBeauty.Application.Common;

public class Result<T>
{
    public bool Succeeded { get; set; }
    public T? Data { get; set; }
    public string? Message { get; set; }
    public List<string> Errors { get; set; } = new();

    public static Result<T> Success(T data, string? message = null)
        => new() { Succeeded = true, Data = data, Message = message };

    public static Result<T> Failure(string error)
        => new() { Succeeded = false, Errors = new List<string> { error } };

    public static Result<T> Failure(List<string> errors)
        => new() { Succeeded = false, Errors = errors };
}

public class PagedResult<T>
{
    public List<T> Items { get; set; } = new();
    public int PageIndex { get; set; }
    public int PageSize { get; set; }
    public int TotalCount { get; set; }
    public int TotalPages => (int)Math.Ceiling(TotalCount / (double)PageSize);
    public bool HasPreviousPage => PageIndex > 1;
    public bool HasNextPage => PageIndex < TotalPages;

    public PagedResult(List<T> items, int count, int pageIndex, int pageSize)
    {
        Items = items;
        TotalCount = count;
        PageIndex = pageIndex;
        PageSize = pageSize;
    }

    public PagedResult() { }
}

/// <summary>Telegram Mini App settings. Sign-in through Telegram stays off while BotToken is empty.</summary>
public class TelegramSettings
{
    public string BotToken { get; set; } = string.Empty;

    /// <summary>How old Telegram's signed launch data may be before it is refused.</summary>
    public TimeSpan MaxAuthAge { get; set; } = TimeSpan.FromHours(24);
}

public class StoreShippingSettings
{
    public decimal FreeShippingThreshold { get; set; } = 10000m;
    public decimal StandardShippingFee { get; set; } = 400m;
}

/// <summary>Normalises client-supplied paging so a request can't ask for every row at once.</summary>
public static class Paging
{
    public const int MaxPageSize = 100;

    public static (int PageIndex, int PageSize) Normalize(int pageIndex, int pageSize) =>
        (Math.Max(1, pageIndex), Math.Clamp(pageSize, 1, MaxPageSize));
}
