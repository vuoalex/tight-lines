using System.Globalization;
using TightLines.Core.Enums;
using TightLines.Core.Posts;
using TightLines.Web.Data.Entities;

namespace TightLines.Web.Endpoints;

// Multipart fields arrive as strings. Parse on the wire using the same formats in every locale.
internal sealed record PostForm(
    string Text, VisibilityLevel Visibility, string? Species, decimal? Weight, string? Location,
    DateOnly? EventDate, IFormFile? Image, string? ImageAltText, ImageAction ImageAction, int Version)
{
    public static PostForm Read(IFormCollection form, Post? existing, Dictionary<string, string[]> errors)
    {
        string? Field(string name, int? maxLength = null)
        {
            var value = form[name].ToString().Trim();
            if (value.Length > maxLength)
            {
                errors[name] = [$"Use at most {maxLength} characters."];
            }
            return value.Length == 0 ? null : value;
        }

        var text = Field("text", Post.MaxTextLength);

        var visibilityName = form["visibility"].ToString();
        if (!Enum.TryParse<VisibilityLevel>(visibilityName, out var visibility) ||
            Enum.GetName(visibility) != visibilityName)
        {
            errors["visibility"] = ["Choose Private, Friends, Followers or Public."];
        }

        var species = Field("species", Post.MaxSpeciesLength);
        var location = Field("location", Post.MaxLocationLength);
        decimal? weight = null;
        if (Field("weight") is { } kg)
        {
            if (decimal.TryParse(kg, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
                && number is > 0 and <= 9999.999m && number.Scale <= 3)
            {
                weight = number;
            }
            else
            {
                errors["weight"] = ["Enter a weight from 0.001 to 9999.999 kg with up to three decimals."];
            }
        }

        DateOnly? eventDate = null;
        if (Field("eventDate") is { } date)
        {
            if (DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None,
                out var day) && day <= DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1))
            {
                eventDate = day;
            }
            else
            {
                errors["eventDate"] = ["Enter a valid date in YYYY-MM-DD format."];
            }
        }

        var image = form.Files["image"];
        if (form.Files.Count > 1 || (form.Files.Count == 1 && image is null))
        {
            errors["image"] = ["Upload at most one file named image."];
        }

        var version = 0;
        var action = image is null ? ImageAction.Keep : ImageAction.Replace;
        if (existing is null && form.ContainsKey("imageAction"))
        {
            errors["imageAction"] = ["Only specify an image action when editing a post."];
        }
        if (existing is not null)
        {
            if (!int.TryParse(form["version"], NumberStyles.None, CultureInfo.InvariantCulture, out version) || version < 1)
            {
                errors["version"] = ["A positive post version is required."];
            }

            var actionName = form["imageAction"].ToString();
            if (!Enum.TryParse(actionName, out action) || Enum.GetName(action) != actionName)
            {
                errors["imageAction"] = ["Choose Keep, Replace or Remove."];
            }
            else if ((action == ImageAction.Replace) != (image is not null))
            {
                errors["image"] = [image is null ? "Choose a replacement photo." : "Only Replace accepts a new photo."];
            }
            else if (action == ImageAction.Remove && existing.ImageKey is null)
            {
                errors["imageAction"] = ["There is no photo to remove."];
            }
        }

        var alt = Field("imageAltText", Post.MaxAltTextLength);
        var hasImage = image is not null || (action == ImageAction.Keep && existing?.ImageKey is not null);
        if (!hasImage && text is null)
        {
            errors["text"] = ["Write a few words or add a photo."];
        }

        if (hasImage && alt is null)
        {
            errors["imageAltText"] = ["Describe the photo."];
        }
        else if (!hasImage && alt is not null)
        {
            errors["imageAltText"] = ["Remove the description when there is no photo."];
        }

        return new PostForm(text ?? "", visibility, species, weight, location, eventDate, image, alt, action, version);
    }
}
