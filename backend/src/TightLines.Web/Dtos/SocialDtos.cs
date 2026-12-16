using System.ComponentModel.DataAnnotations;

namespace TightLines.Web.Dtos;

public sealed record BlockByHandleRequest([Required] string Handle);

public sealed record SocialUser(int Id, string Handle, string DisplayName);

public sealed record FriendRequestsResponse(SocialUser[] Incoming, SocialUser[] Outgoing);
