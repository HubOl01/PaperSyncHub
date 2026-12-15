namespace app.Models;

public class ArticleTemplate
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string Format { get; set; } = ""; // "blank", "scientific", "academic"
    public string CategoryName => Format switch
    {
        "blank" => "ГОСТ",
        "scientific" => "Научные статьи",
        "academic" => "Академические",
        _ => Format
    };
    public string Body { get; set; } = "";
    public string[] Examples { get; set; } = [];
}