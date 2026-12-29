using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using WhatsAppCloud;
using WhatsAppCloud.Models;

namespace WhatsAppCloud.Tests
{
    public class WhatsAppClientTests
    {
        private const string PhoneNumberId = "123456789";
        private const string AccessToken = "test-token";

        private static WhatsAppClientOptions Options() => new WhatsAppClientOptions
        {
            PhoneNumberId = PhoneNumberId,
            AccessToken = AccessToken
        };

        private const string SuccessJson = @"{
            ""messaging_product"": ""whatsapp"",
            ""contacts"": [{ ""input"": ""201012345678"", ""wa_id"": ""201012345678"" }],
            ""messages"": [{ ""id"": ""wamid.test123"" }]
        }";

        [Test]
        public async Task SendTextAsync_PostsCorrectPayload()
        {
            var handler = new FakeHandler(SuccessJson);
            var client = new WhatsAppClient(Options(), new HttpClient(handler));

            var result = await client.SendTextAsync("201012345678", "Hello!");

            Assert.That(result.Successful, Is.True);
            Assert.That(result.MessageId, Is.EqualTo("wamid.test123"));
            Assert.That(result.To, Is.EqualTo("201012345678"));

            Assert.That(handler.RequestUrl, Is.EqualTo("https://graph.facebook.com/v26.0/123456789/messages"));
            Assert.That(handler.AuthScheme, Is.EqualTo("Bearer"));
            Assert.That(handler.AuthParameter, Is.EqualTo(AccessToken));

            var body = handler.RequestBody;
            using (var doc = JsonDocument.Parse(body))
            {
                var root = doc.RootElement;
                Assert.That(root.GetProperty("messaging_product").GetString(), Is.EqualTo("whatsapp"));
                Assert.That(root.GetProperty("to").GetString(), Is.EqualTo("201012345678"));
                Assert.That(root.GetProperty("type").GetString(), Is.EqualTo("text"));
                Assert.That(root.GetProperty("text").GetProperty("body").GetString(), Is.EqualTo("Hello!"));
            }
        }

        [Test]
        public async Task SendTemplateAsync_IncludesBodyParameters()
        {
            var handler = new FakeHandler(SuccessJson);
            var client = new WhatsAppClient(Options(), new HttpClient(handler));

            var result = await client.SendTemplateAsync(
                "201012345678", "order_update", "en_US", new[] { "Eslam", "12345" });

            Assert.That(result.Successful, Is.True);

            var body = handler.RequestBody;
            using (var doc = JsonDocument.Parse(body))
            {
                var template = doc.RootElement.GetProperty("template");
                Assert.That(template.GetProperty("name").GetString(), Is.EqualTo("order_update"));
                Assert.That(template.GetProperty("language").GetProperty("code").GetString(), Is.EqualTo("en_US"));
                var parameters = template.GetProperty("components")[0]
                    .GetProperty("parameters").EnumerateArray().ToList();
                Assert.That(parameters.Count, Is.EqualTo(2));
                Assert.That(parameters[0].GetProperty("text").GetString(), Is.EqualTo("Eslam"));
                Assert.That(parameters[1].GetProperty("text").GetString(), Is.EqualTo("12345"));
            }
        }

        [Test]
        public async Task SendImageAsync_PostsImagePayload()
        {
            var handler = new FakeHandler(SuccessJson);
            var client = new WhatsAppClient(Options(), new HttpClient(handler));

            var result = await client.SendImageAsync(
                "201012345678", "https://example.com/pic.jpg", "Nice pic");

            Assert.That(result.Successful, Is.True);

            var body = handler.RequestBody;
            using (var doc = JsonDocument.Parse(body))
            {
                Assert.That(doc.RootElement.GetProperty("type").GetString(), Is.EqualTo("image"));
                var image = doc.RootElement.GetProperty("image");
                Assert.That(image.GetProperty("link").GetString(), Is.EqualTo("https://example.com/pic.jpg"));
                Assert.That(image.GetProperty("caption").GetString(), Is.EqualTo("Nice pic"));
            }
        }

        [Test]
        public void ApiError_ThrowsWhatsAppApiExceptionWithCode()
        {
            const string errorJson = @"{ ""error"": {
                ""message"": ""Invalid parameter"", ""type"": ""OAuthException"", ""code"": 131030 } }";

            var ex = Assert.Throws<WhatsAppApiException>((Action)(() =>
                WhatsAppClient.ParseSendResponse(errorJson)));

            Assert.That(ex!.Code, Is.EqualTo(131030));
            Assert.That(ex.ErrorType, Is.EqualTo("OAuthException"));
            Assert.That(ex.Message.Contains("Invalid parameter"), Is.True);
        }

        [Test]
        public void MissingOptions_Throw()
        {
            Assert.Throws<ArgumentException>((Action)(() =>
                new WhatsAppClient(new WhatsAppClientOptions { AccessToken = "x" })));
            Assert.Throws<ArgumentException>((Action)(() =>
                new WhatsAppClient(new WhatsAppClientOptions { PhoneNumberId = "x" })));
        }

        [Test]
        public async Task SendVideoAsync_PostsVideoPayload()
        {
            var handler = new FakeHandler(SuccessJson);
            var client = new WhatsAppClient(Options(), new HttpClient(handler));

            var result = await client.SendVideoAsync("201012345678", "https://example.com/v.mp4", "Watch this");

            Assert.That(result.Successful, Is.True);
            using (var doc = JsonDocument.Parse(handler.RequestBody))
            {
                Assert.That(doc.RootElement.GetProperty("type").GetString(), Is.EqualTo("video"));
                Assert.That(doc.RootElement.GetProperty("video").GetProperty("link").GetString(), Is.EqualTo("https://example.com/v.mp4"));
            }
        }

        [Test]
        public async Task SendLocationAsync_PostsCoordinates()
        {
            var handler = new FakeHandler(SuccessJson);
            var client = new WhatsAppClient(Options(), new HttpClient(handler));

            await client.SendLocationAsync("201012345678", 30.0444, 31.2357, "Cairo", "Egypt");

            using (var doc = JsonDocument.Parse(handler.RequestBody))
            {
                var loc = doc.RootElement.GetProperty("location");
                Assert.That(loc.GetProperty("latitude").GetDouble(), Is.EqualTo(30.0444).Within(0.0001));
                Assert.That(loc.GetProperty("longitude").GetDouble(), Is.EqualTo(31.2357).Within(0.0001));
                Assert.That(loc.GetProperty("name").GetString(), Is.EqualTo("Cairo"));
            }
        }

        [Test]
        public async Task SendButtonsAsync_PostsInteractiveButtons()
        {
            var handler = new FakeHandler(SuccessJson);
            var client = new WhatsAppClient(Options(), new HttpClient(handler));

            await client.SendButtonsAsync("201012345678", "Pick one",
                new[] { new ReplyButton { Id = "yes", Title = "Yes" }, new ReplyButton { Id = "no", Title = "No" } },
                "footer here");

            using (var doc = JsonDocument.Parse(handler.RequestBody))
            {
                var interactive = doc.RootElement.GetProperty("interactive");
                Assert.That(interactive.GetProperty("type").GetString(), Is.EqualTo("button"));
                var buttons = interactive.GetProperty("action").GetProperty("buttons")
                    .EnumerateArray().ToList();
                Assert.That(buttons.Count, Is.EqualTo(2));
                Assert.That(buttons[0].GetProperty("reply").GetProperty("id").GetString(), Is.EqualTo("yes"));
                Assert.That(interactive.GetProperty("footer").GetProperty("text").GetString(), Is.EqualTo("footer here"));
            }
        }

        [Test]
        public async Task SendListAsync_PostsInteractiveList()
        {
            var handler = new FakeHandler(SuccessJson);
            var client = new WhatsAppClient(Options(), new HttpClient(handler));

            await client.SendListAsync("201012345678", "Choose", "Open",
                new[]
                {
                    new ListSection
                    {
                        Title = "Drinks",
                        Rows = new List<ListRow>
                        {
                            new ListRow { Id = "tea", Title = "Tea" },
                            new ListRow { Id = "coffee", Title = "Coffee", Description = "Hot" }
                        }
                    }
                });

            using (var doc = JsonDocument.Parse(handler.RequestBody))
            {
                var interactive = doc.RootElement.GetProperty("interactive");
                Assert.That(interactive.GetProperty("type").GetString(), Is.EqualTo("list"));
                var rows = interactive.GetProperty("action").GetProperty("sections")[0]
                    .GetProperty("rows").EnumerateArray().ToList();
                Assert.That(rows.Count, Is.EqualTo(2));
                Assert.That(rows[1].GetProperty("id").GetString(), Is.EqualTo("coffee"));
            }
        }

        [Test]
        public async Task MarkAsReadAsync_PostsReadStatus()
        {
            var handler = new FakeHandler(@"{ ""success"": true }");
            var client = new WhatsAppClient(Options(), new HttpClient(handler));

            await client.MarkAsReadAsync("wamid.abc");

            using (var doc = JsonDocument.Parse(handler.RequestBody))
            {
                Assert.That(doc.RootElement.GetProperty("status").GetString(), Is.EqualTo("read"));
                Assert.That(doc.RootElement.GetProperty("message_id").GetString(), Is.EqualTo("wamid.abc"));
            }
        }

        [Test]
        public async Task ReplyToMessageId_AddsContext()
        {
            var handler = new FakeHandler(SuccessJson);
            var client = new WhatsAppClient(Options(), new HttpClient(handler));

            await client.SendTextAsync("201012345678", "replying", replyToMessageId: "wamid.orig");

            using (var doc = JsonDocument.Parse(handler.RequestBody))
            {
                Assert.That(doc.RootElement.GetProperty("context").GetProperty("message_id").GetString(), Is.EqualTo("wamid.orig"));
            }
        }

        // ---------- media upload & media IDs ----------

        [Test]
        public async Task UploadMediaAsync_Stream_PostsMultipartAndReturnsMediaId()
        {
            var handler = new FakeHandler(@"{ ""id"": ""mid.123"" }");
            var client = new WhatsAppClient(Options(), new HttpClient(handler));

            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes("fake-png-bytes")))
            {
                var result = await client.UploadMediaAsync(stream, "pic.png", "image/png");

                Assert.That(result.Successful, Is.True);
                Assert.That(result.MediaId, Is.EqualTo("mid.123"));
            }

            Assert.That(handler.RequestUrl, Is.EqualTo("https://graph.facebook.com/v26.0/123456789/media"));
            Assert.That(handler.RequestMethod, Is.EqualTo("POST"));
            Assert.That(handler.AuthScheme, Is.EqualTo("Bearer"));
            Assert.That(handler.RequestContentType.StartsWith(
                "multipart/form-data", StringComparison.OrdinalIgnoreCase), Is.True);
            // The multipart body must carry Meta's three required fields.
            Assert.That(handler.RequestBody.Contains("messaging_product"), Is.True);
            Assert.That(handler.RequestBody.Contains("pic.png"), Is.True);
            Assert.That(handler.RequestBody.Contains("image/png"), Is.True);
        }

        [Test]
        public async Task UploadMediaAsync_FilePath_UploadsFileContents()
        {
            var handler = new FakeHandler(@"{ ""id"": ""mid.456"" }");
            var client = new WhatsAppClient(Options(), new HttpClient(handler));

            var tempPath = Path.Combine(Path.GetTempPath(), $"wacloud-{Guid.NewGuid():N}.txt");
            await File.WriteAllTextAsync(tempPath, "hello-media");
            try
            {
                var result = await client.UploadMediaAsync(tempPath, "text/plain");
                Assert.That(result.MediaId, Is.EqualTo("mid.456"));
                Assert.That(handler.RequestBody.Contains("hello-media"), Is.True);
            }
            finally
            {
                File.Delete(tempPath);
            }
        }

        [Test]
        public void UploadMediaAsync_Error_ThrowsWhatsAppApiException()
        {
            var handler = new FakeHandler(@"{ ""error"": {
                ""message"": ""Invalid file type"", ""type"": ""OAuthException"", ""code"": 131052 } }");
            var client = new WhatsAppClient(Options(), new HttpClient(handler));

            using (var stream = new MemoryStream(new byte[] { 1, 2, 3 }))
            {
                var ex = Assert.ThrowsAsync<WhatsAppApiException>((Func<Task>)(async () =>
                    await client.UploadMediaAsync(stream, "x.bin", "application/octet-stream")));
                Assert.That(ex!.Code, Is.EqualTo(131052));
            }
        }

        [Test]
        public void UploadMediaAsync_InvalidArguments_Throw()
        {
            var client = new WhatsAppClient(Options(), new HttpClient(new FakeHandler("{}")));

            Assert.ThrowsAsync<ArgumentNullException>((Func<Task>)(async () =>
                await client.UploadMediaAsync((Stream)null!, "x.png", "image/png")));
            Assert.ThrowsAsync<ArgumentException>((Func<Task>)(async () =>
                await client.UploadMediaAsync(" ", "image/png")));
            Assert.ThrowsAsync<ArgumentException>((Func<Task>)(async () =>
                await client.UploadMediaAsync(new MemoryStream(), "x.png", " ")));
        }

        [Test]
        public async Task SendImageByIdAsync_PostsIdInsteadOfLink()
        {
            var handler = new FakeHandler(SuccessJson);
            var client = new WhatsAppClient(Options(), new HttpClient(handler));

            var result = await client.SendImageByIdAsync("201012345678", "mid.123", "Nice pic");

            Assert.That(result.Successful, Is.True);
            using (var doc = JsonDocument.Parse(handler.RequestBody))
            {
                Assert.That(doc.RootElement.GetProperty("type").GetString(), Is.EqualTo("image"));
                var image = doc.RootElement.GetProperty("image");
                Assert.That(image.GetProperty("id").GetString(), Is.EqualTo("mid.123"));
                Assert.That(image.GetProperty("caption").GetString(), Is.EqualTo("Nice pic"));
                Assert.Throws<KeyNotFoundException>((Action)(() => image.GetProperty("link")));
            }
        }

        [Test]
        public async Task SendVideoByIdAsync_PostsIdPayload()
        {
            var handler = new FakeHandler(SuccessJson);
            var client = new WhatsAppClient(Options(), new HttpClient(handler));

            await client.SendVideoByIdAsync("201012345678", "mid.vid");

            using (var doc = JsonDocument.Parse(handler.RequestBody))
            {
                Assert.That(doc.RootElement.GetProperty("video").GetProperty("id").GetString(), Is.EqualTo("mid.vid"));
            }
        }

        [Test]
        public async Task SendAudioByIdAsync_PostsIdPayload()
        {
            var handler = new FakeHandler(SuccessJson);
            var client = new WhatsAppClient(Options(), new HttpClient(handler));

            await client.SendAudioByIdAsync("201012345678", "mid.aud");

            using (var doc = JsonDocument.Parse(handler.RequestBody))
            {
                Assert.That(doc.RootElement.GetProperty("audio").GetProperty("id").GetString(), Is.EqualTo("mid.aud"));
            }
        }

        [Test]
        public async Task SendDocumentByIdAsync_PostsIdAndFilename()
        {
            var handler = new FakeHandler(SuccessJson);
            var client = new WhatsAppClient(Options(), new HttpClient(handler));

            await client.SendDocumentByIdAsync("201012345678", "mid.doc", "invoice.pdf");

            using (var doc = JsonDocument.Parse(handler.RequestBody))
            {
                var document = doc.RootElement.GetProperty("document");
                Assert.That(document.GetProperty("id").GetString(), Is.EqualTo("mid.doc"));
                Assert.That(document.GetProperty("filename").GetString(), Is.EqualTo("invoice.pdf"));
            }
        }

        [Test]
        public async Task SendStickerByIdAsync_PostsIdPayload()
        {
            var handler = new FakeHandler(SuccessJson);
            var client = new WhatsAppClient(Options(), new HttpClient(handler));

            await client.SendStickerByIdAsync("201012345678", "mid.stk");

            using (var doc = JsonDocument.Parse(handler.RequestBody))
            {
                Assert.That(doc.RootElement.GetProperty("sticker").GetProperty("id").GetString(), Is.EqualTo("mid.stk"));
            }
        }

        [Test]
        public void SendById_EmptyMediaId_Throws()
        {
            var client = new WhatsAppClient(Options(), new HttpClient(new FakeHandler(SuccessJson)));

            Assert.ThrowsAsync<ArgumentException>((Func<Task>)(async () =>
                await client.SendImageByIdAsync("201012345678", " ")));
        }

        [Test]
        public async Task GetMediaInfoAsync_ParsesMetadata()
        {
            var handler = new FakeHandler(@"{
                ""id"": ""mid.123"",
                ""url"": ""https://lookaside.fbsbx.com/x"",
                ""mime_type"": ""image/jpeg"",
                ""sha256"": ""c2hhMjU2"",
                ""file_size"": ""109982""
            }");
            var client = new WhatsAppClient(Options(), new HttpClient(handler));

            var info = await client.GetMediaInfoAsync("mid.123");

            Assert.That(handler.RequestUrl, Is.EqualTo("https://graph.facebook.com/v26.0/mid.123"));
            Assert.That(handler.RequestMethod, Is.EqualTo("GET"));
            Assert.That(info, Is.Not.Null);
            Assert.That(info!.Id, Is.EqualTo("mid.123"));
            Assert.That(info.Url, Is.EqualTo("https://lookaside.fbsbx.com/x"));
            Assert.That(info.MimeType, Is.EqualTo("image/jpeg"));
            Assert.That(info.Sha256, Is.EqualTo("c2hhMjU2"));
            Assert.That(info.FileSizeBytes, Is.EqualTo(109982));
        }

        [Test]
        public async Task DeleteMediaAsync_ReturnsTrueOnSuccess()
        {
            var handler = new FakeHandler(@"{ ""success"": true }");
            var client = new WhatsAppClient(Options(), new HttpClient(handler));

            var deleted = await client.DeleteMediaAsync("mid.123");

            Assert.That(deleted, Is.True);
            Assert.That(handler.RequestUrl, Is.EqualTo("https://graph.facebook.com/v26.0/mid.123"));
            Assert.That(handler.RequestMethod, Is.EqualTo("DELETE"));
            Assert.That(handler.AuthScheme, Is.EqualTo("Bearer"));
        }

        private class FakeHandler : HttpMessageHandler
        {
            private readonly string _responseJson;
            public string RequestUrl { get; private set; } = string.Empty;
            public string RequestMethod { get; private set; } = string.Empty;
            public string? AuthScheme { get; private set; }
            public string? AuthParameter { get; private set; }
            public string RequestBody { get; private set; } = string.Empty;
            public string RequestContentType { get; private set; } = string.Empty;

            public FakeHandler(string responseJson) => _responseJson = responseJson;

            protected override async Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request, CancellationToken cancellationToken)
            {
                // Capture everything while the request is still alive.
                RequestUrl = request.RequestUri?.ToString() ?? string.Empty;
                RequestMethod = request.Method.Method;
                AuthScheme = request.Headers.Authorization?.Scheme;
                AuthParameter = request.Headers.Authorization?.Parameter;
                RequestContentType = request.Content?.Headers.ContentType?.ToString() ?? string.Empty;
                RequestBody = request.Content == null
                    ? string.Empty
                    : await request.Content.ReadAsStringAsync();

                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(_responseJson, Encoding.UTF8, "application/json")
                };
            }
        }
    }
}
