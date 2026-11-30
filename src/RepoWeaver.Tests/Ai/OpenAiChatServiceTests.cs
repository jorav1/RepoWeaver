using System;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using RepoWeaver.Services.Ai;
using Xunit;

namespace RepoWeaver.Tests;

// One runnable check for the text-only OpenAI-compatible chat client: URL/payload construction and response parsing.
public class OpenAiChatServiceTests
{
    private static (OpenAiChatService service, StubHandler handler) Create()
    {
        var handler = new StubHandler();
        return (new OpenAiChatService(new TestFactory(handler), NullLogger<OpenAiChatService>.Instance), handler);
    }

    [Fact]
    public async Task Posts_Enhancement_Prompt_And_Returns_Model_Text()
    {
        const string description = "my broken thing";
        var (service, handler) = Create();

        handler.RespondWith(async request =>
        {
            // Wire-level assertions: method, URL after TrimEnd('/'), auth header, payload shape.
            Assert.True(request.Method == HttpMethod.Post);
            Assert.Equal("http://lm.test/v1/chat/completions", request.RequestUri.ToString());   // no double slash

            var authorization = request.Headers.Authorization;
            Assert.NotNull(authorization);
            Assert.Contains("Bearer tok", authorization!.ToString()!);

            using var doc = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            var root = doc.RootElement;
            Assert.Equal("m1", root.GetProperty("model").GetString());
            string? content = root.GetProperty("messages")[0].GetProperty("content").GetString();
            Assert.True(content != null && content.Contains(description), "prompt must carry the original description");

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"choices":[{"message":{"role":"assistant","content":"ENHANCED TEXT"}}]}""",
                    System.Text.Encoding.UTF8, "application/json"),
            };
        });

        var result = await service.EnhanceIssueDescriptionAsync(
            "http://lm.test/", "m1", "tok", description, CancellationToken.None);
        Assert.True(result == "ENHANCED TEXT");   // exact passthrough of the model text
    }

    [Fact]
    public async Task Throws_With_Status_And_Body_On_Error_Response()
    {
        var (service, handler) = Create();

        Uri? seenUri = null;
        handler.RespondWith(request =>
        {
            seenUri = request.RequestUri;   // captured out for the post-hoc URL check
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway)
            {
                Content = new StringContent("boom", System.Text.Encoding.UTF8, "text/plain"),
            });
        });

        InvalidOperationException? ex = null;
        try
        {
            await service.EnhanceIssueDescriptionAsync(
                "http://lm.test", "m1", null, "x", CancellationToken.None);
        }
        catch (InvalidOperationException e)
        {
            ex = e;   // xunit v3 Throws surface not needed — plain capture + proven asserts below
        }

        Assert.NotNull(ex);
        Assert.True(ex!.Message == "API error: BadGateway - boom");
        // No trailing slash in the endpoint → exact URL.
        Assert.Equal("http://lm.test/v1/chat/completions", seenUri?.ToString());
    }

    private sealed class TestFactory : IHttpClientFactory
    {
        public TestFactory(HttpMessageHandler handler) => _handler = handler;
        private readonly HttpMessageHandler _handler;
        public HttpClient CreateClient(string name) => new(_handler);
    }

    // ponytail: no shared stub-handler helper in the test project, so keep it local.
    private sealed class StubHandler : HttpMessageHandler
    {
        private Func<HttpRequestMessage, Task<HttpResponseMessage>>? _respond;   // tests always call RespondWith first

        public void RespondWith(Func<HttpRequestMessage, Task<HttpResponseMessage>> respond) => _respond = respond;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => _respond?.Invoke(request) ?? throw new InvalidOperationException("RespondWith not called");
    }
}
