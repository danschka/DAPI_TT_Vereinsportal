namespace TT_Website.Models;

public sealed record ActionCard(string Slug, string Title, string Url, string? Cover, int PageId, bool IsActive)
{
    // Keep references separate from overrides so a changed or private gallery never leaves a saved cover behind.
    public static IEnumerable<CmsContentBlock> IncludeChildren(IEnumerable<CmsContentBlock> blocks,
        IReadOnlyDictionary<int, ActionCard> children)
    {
        var remaining = children.Keys.ToHashSet();
        foreach (var block in blocks)
            if (block.ActionPageId is not int id || remaining.Remove(id))
                yield return block;

        foreach (var id in children.Keys.Where(remaining.Contains))
            yield return new CmsContentBlock(null, "", ActionPageId: id);
    }

    public static IEnumerable<CmsContentBlock> ForDisplay(IEnumerable<CmsContentBlock> blocks,
        IReadOnlyDictionary<int, ActionCard> children, bool includeDrafts = false)
    {
        foreach (var block in IncludeChildren(blocks, children))
        {
            if (block.CardHidden) continue;
            if (block.ActionPageId is not int id)
            {
                yield return block;
                continue;
            }
            var child = children[id];
            if (!child.IsActive && !includeDrafts) continue;
            yield return block with
            {
                ImagePath = block.HasImage ? block.ImagePath : child.Cover,
                ImageCaption = string.IsNullOrWhiteSpace(block.ImageCaption) ? child.Title : block.ImageCaption,
                CardUrl = string.IsNullOrWhiteSpace(block.CardUrl) ? child.Url : block.CardUrl,
                IllustrationSlug = child.Slug,
                Inactive = !child.IsActive
            };
        }
    }
}
