namespace TT_Website.Models;

public class NewsPost
{
    public int Id { get; set; }

    public string Title { get; set; } = "";
    public string Content { get; set; } = "";

    public string? ImagePath { get; set; }

    public string? Source { get; set; }
    public string? VideoSource { get; set; }
    public bool Imported { get; set; }
    public string? GalleryJson { get; set; }
    [System.ComponentModel.DataAnnotations.Schema.NotMapped, System.Text.Json.Serialization.JsonIgnore]
    public List<NewsPhoto> Photos => GalleryJson is not null
        ? System.Text.Json.JsonSerializer.Deserialize<List<NewsPhoto>>(GalleryJson) ?? []
        : string.IsNullOrWhiteSpace(ImagePath) ? [] : [new() { Path = ImagePath, Alt = Title }];

    public void SetPhotos(List<NewsPhoto> photos)
    {
        ImagePath = photos.FirstOrDefault()?.Path;
        GalleryJson = System.Text.Json.JsonSerializer.Serialize(photos);
    }

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    public bool IsPublished { get; set; } = true;
}
