namespace LuminaBeauty.Application.DTOs.Ai;

public class GenerateProductDescriptionRequest
{
    public string Name { get; set; } = string.Empty;
    public string? CategoryName { get; set; }
    public string? BrandName { get; set; }
}

public class GenerateProductDescriptionResponse
{
    public string ShortDescription { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
}
