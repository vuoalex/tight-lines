namespace TightLines.Web.Dtos;

public sealed record InteractionSummary(int LikeCount, bool LikedByMe, int CommentCount);

public sealed record LikeState(int LikeCount, bool LikedByMe);

/// <summary>
/// <see cref="Items"/> holds only members the viewer may identify. <see cref="AnonymousCount"/> covers the rest
/// across all pages, so names on a later page are never counted as anonymous.
/// </summary>
public sealed record LikerPage(PostAuthor[] Items, string? NextCursor, int LikeCount, int AnonymousCount);

public sealed record AddCommentRequest(string? Body);

/// <summary>Signed with the commenter's name even if their profile is restricted.</summary>
public sealed record PostComment(int Id, PostAuthor Author, string Body, DateTimeOffset CreatedAt, bool CanDelete);

// Every count below includes only the comments this viewer can see.

public sealed record CommentPage(PostComment[] Items, string? NextCursor, int CommentCount);

public sealed record AddCommentResponse(PostComment Comment, int CommentCount);

public sealed record DeleteCommentResponse(int CommentCount);
