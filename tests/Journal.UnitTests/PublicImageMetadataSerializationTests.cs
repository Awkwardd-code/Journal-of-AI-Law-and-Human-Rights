using Journal.Core;
using Journal.Core.Authentication;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;

namespace Journal.UnitTests;

public sealed class PublicImageMetadataSerializationTests
{
    [Fact]
    public void PublicContentImageReferencesRoundTripThroughMongoDocuments()
    {
        AssertImageReference(
            new Author { ProfileImageUrl = "/media/authors/editorial-profile.webp" },
            nameof(Author.ProfileImageUrl));
        AssertImageReference(
            new JournalIssue { CoverImageUrl = "/media/issues/volume-1-cover.webp" },
            nameof(JournalIssue.CoverImageUrl));
        AssertImageReference(
            new Article { CoverImageUrl = "/media/articles/research-cover.webp" },
            nameof(Article.CoverImageUrl));
        AssertImageReference(
            new CallForPapers { CoverImageUrl = "/media/calls/ai-governance.webp" },
            nameof(CallForPapers.CoverImageUrl));
        AssertImageReference(
            new EditorialBoardMember { PortraitImageUrl = "/media/board/member.webp" },
            nameof(EditorialBoardMember.PortraitImageUrl));
        AssertImageReference(
            new JournalAnnouncement { FeaturedImageUrl = "/media/announcements/conference.webp" },
            nameof(JournalAnnouncement.FeaturedImageUrl));
    }

    [Fact]
    public void CloudinaryImageMetadataRoundTripsWithProfileAndContentRecords()
    {
        var image = new ImageAsset
        {
            PublicId = "journal/articles/research-cover",
            AssetId = "asset-id",
            SecureUrl = "https://res.cloudinary.com/test-cloud/image/upload/research-cover.webp",
            Format = "webp",
            ResourceType = "image",
            Width = 1200,
            Height = 800,
            FileSize = 45_678,
            Folder = "journal/articles",
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        };
        var user = new AuthUser { ProfileImage = image };
        var article = new Article { CoverImage = image };

        var storedUser = BsonSerializer.Deserialize<AuthUser>(user.ToBson());
        var storedArticle = BsonSerializer.Deserialize<Article>(article.ToBson());

        Assert.Equal(image.PublicId, storedUser.ProfileImage?.PublicId);
        Assert.Equal(image.AssetId, storedUser.ProfileImage?.AssetId);
        Assert.Equal(image.SecureUrl, storedArticle.CoverImage?.SecureUrl);
        Assert.Equal(image.Width, storedArticle.CoverImage?.Width);
        Assert.Equal(image.FileSize, storedArticle.CoverImage?.FileSize);
    }

    private static void AssertImageReference<T>(T record, string propertyName)
        where T : JournalDocument
    {
        var document = record.ToBsonDocument();
        Assert.True(document.Contains(propertyName));
        var copy = BsonSerializer.Deserialize<T>(document.ToBson());
        Assert.Equal(
            document[propertyName].AsString,
            typeof(T).GetProperty(propertyName)?.GetValue(copy));
    }
}
