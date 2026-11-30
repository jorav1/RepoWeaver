using RepoWeaver.Data.Entities;
using RepoWeaver.Mappings;
using RepoWeaver.Models;
using Xunit;

namespace RepoWeaver.Tests;

public class ProjectMappingsTests
{
    [Fact]
    public void IssueEnhancementTriple_RoundTrips_Entity_And_Model()
    {
        var entity = new ProjectEntity
        {
            Name = "p",
            IssueEnhancementEndpoint = "http://enhance:1234",
            IssueEnhancementAuthToken = "tok-e",
            IssueEnhancementModelName = "enhance-model",
        };

        var model = entity.ToModel();
        Assert.Equal("http://enhance:1234", model.IssueEnhancementEndpoint);
        Assert.Equal("tok-e", model.IssueEnhancementAuthToken);
        Assert.Equal("enhance-model", model.IssueEnhancementModelName);

        var target = new ProjectEntity();
        model.UpdateEntity(target);
        Assert.Equal("http://enhance:1234", target.IssueEnhancementEndpoint);
        Assert.Equal("tok-e", target.IssueEnhancementAuthToken);
        Assert.Equal("enhance-model", target.IssueEnhancementModelName);
    }
}
