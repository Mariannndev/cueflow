using System.Text.Json.Serialization;
using Cueflow.Media.Catalog;

namespace Cueflow.Media.Queue;

/// <summary>A track as Cueflow writes it to its files (queues, the owner's playlists).</summary>
internal sealed class SavedTrack
{
    public string Source { get; set; } = "";
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Artist { get; set; } = "";
    public string Album { get; set; } = "";
    public TimeSpan Duration { get; set; }
    public string? Image { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Explicit { get; set; }

    public static SavedTrack From(SourcedTrack t) => new()
    {
        Source = t.Source, Id = t.Original.Id, Title = t.Original.Title, Artist = t.Original.Artist,
        Album = t.Original.Album, Duration = t.Original.Duration, Image = t.Original.Image, Explicit = t.Original.Explicit,
    };

    public SourcedTrack? ToTrack() => string.IsNullOrWhiteSpace(Source) || string.IsNullOrWhiteSpace(Id) ? null
        : new SourcedTrack(Source, new CatalogTrack(Id, Title ?? "", Artist ?? "", Album ?? "", Duration, Image, Explicit: Explicit));
}
