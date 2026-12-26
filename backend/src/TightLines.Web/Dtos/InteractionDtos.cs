namespace TightLines.Web.Dtos;

public sealed record LikeState(int LikeCount, bool LikedByMe);

/// <summary>
/// <see cref="Items"/> holds only members the viewer may identify. <see cref="AnonymousCount"/> covers the rest
/// across all pages, so names on a later page are never counted as anonymous.
/// </summary>
public sealed record LikerPage(PostAuthor[] Items, string? NextCursor, int LikeCount, int AnonymousCount);
