using Journal.Core;

namespace Journal.UnitTests;

public sealed class PublicModelsTests
{
    [Fact]
    public void Article_DefaultsToNotPublishedAndHasUniqueId()
    {
        var first = new Article();
        var second = new Article();

        Assert.False(first.IsPublished);
        Assert.False(first.IsFeatured);
        Assert.NotEqual(first.Id, second.Id);
    }

    [Fact]
    public void Submission_DefaultsToSubmittedStatus()
    {
        var submission = new ManuscriptSubmission();

        Assert.Equal("Submitted", submission.Status);
    }

    [Fact]
    public void ReviewerApplication_DefaultsToPendingStatus()
    {
        var application = new ReviewerApplication();

        Assert.Equal("Pending", application.Status);
    }
}
