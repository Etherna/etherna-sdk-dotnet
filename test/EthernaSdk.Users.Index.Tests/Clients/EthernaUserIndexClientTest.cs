// Copyright 2020-present Etherna SA
// This file is part of Etherna SDK .Net.
//
// Etherna SDK .Net is free software: you can redistribute it and/or modify it under the terms of the
// GNU Lesser General Public License as published by the Free Software Foundation,
// either version 3 of the License, or (at your option) any later version.
//
// Etherna SDK .Net is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY;
// without even the implied warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.
// See the GNU Lesser General Public License for more details.
//
// You should have received a copy of the GNU Lesser General Public License along with Etherna SDK .Net.
// If not, see <https://www.gnu.org/licenses/>.

using Etherna.Authentication;
using Etherna.Sdk.Tools.Video.Models;
using Etherna.SwarmSdk.Models;
using Moq;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Etherna.Sdk.Users.Index.Clients
{
    public class EthernaUserIndexClientTest
    {
        // Consts.
        private const string BatchId = "cccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccccc";
        private const string ManifestReference = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        private const string OwnerAddress = "0x7cd4878e21d9ce3da6611ae27a1b73827af81374";
        private const string V1ThumbnailReference = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

        // Classes.
        private sealed class CannedJsonHandler(string json) : HttpMessageHandler
        {
            // Properties.
            public List<Uri> RequestUris { get; } = [];

            // Protected methods.
            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                RequestUris.Add(request.RequestUri!);
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                });
            }
        }

        // Tests.
        [Fact]
        public async Task GetLastPublishedVideosAsync_GivesTheThumbnailsAsTheIndexDeclaresThem()
        {
            // Setup.
            //the index gives the thumbnail of a v2 manifest by its address, the one of a v1 manifest by its reference
            using var handler = new CannedJsonHandler(
                $$"""
                {
                  "currentPage": 0,
                  "elements": [
                    {
                      "id": "v2Video",
                      "createdAt": 1700000000,
                      "duration": 42,
                      "hash": "{{ManifestReference}}",
                      "ownerAddress": "0x7cd4878e21d9ce3da6611ae27a1b73827af81374",
                      "thumbnail": {
                        "aspectRatio": 1.77,
                        "blurhash": "LEHV6nWB2yk8pyo0adR*.7kCMdnj",
                        "sources": [ { "type": "jpeg", "path": "{{ManifestReference}}/thumb/480.jpeg", "width": 480 } ]
                      },
                      "title": "A v2 video"
                    },
                    {
                      "id": "v1Video",
                      "createdAt": 1600000000,
                      "duration": 21,
                      "hash": "{{ManifestReference}}",
                      "ownerAddress": "0x7cd4878e21d9ce3da6611ae27a1b73827af81374",
                      "thumbnail": {
                        "aspectRatio": 1.77,
                        "blurhash": "LEHV6nWB2yk8pyo0adR*.7kCMdnj",
                        "sources": [ { "path": "{{V1ThumbnailReference}}", "width": 720 } ]
                      },
                      "title": "A v1 video"
                    }
                  ],
                  "maxPage": 0,
                  "pageSize": 20,
                  "totalElements": 2
                }
                """);
            using var httpClient = new HttpClient(handler);
            var indexClient = new EthernaUserIndexClient(
                Mock.Of<IEthernaOpenIdConnectClient>(),
                new Uri("https://index.example/"),
                httpClient);

            // Action.
            var previews = await indexClient.GetLastPublishedVideosAsync(
                cancellationToken: TestContext.Current.CancellationToken);

            // Assert.
            //the index is the only service called: no reference is resolved on Swarm
            Assert.Equal("index.example", Assert.Single(handler.RequestUris).Host);

            var videos = previews.Elements.ToArray();
            Assert.Equal(["v2Video", "v1Video"], videos.Select(v => v.Id));

            //a v2 thumbnail is reached at its uri in the manifest of the video
            var (v2Uri, v2Source) = Assert.Single(videos[0].Thumbnail.Sources);
            Assert.Null(v2Source.ContentSwarmReference);
            Assert.Equal("480.jpeg", v2Source.FileName);
            Assert.Equal(ImageType.Jpeg, v2Source.ImageType);
            Assert.Equal(new SwarmUri("thumb/480.jpeg", UriKind.Relative), v2Uri);
            Assert.Equal(480, v2Source.Width);

            //a v1 thumbnail is referred directly
            var (_, v1Source) = Assert.Single(videos[1].Thumbnail.Sources);
            Assert.Equal(SwarmReference.FromString(V1ThumbnailReference), v1Source.ContentSwarmReference);
            Assert.Equal(720, v1Source.Width);
        }

        [Fact]
        public async Task GetVideosByOwnerAsync_ReadsAVideoWithoutPostageBatch()
        {
            // Setup.
            //the index gives no batch id for a video published without postage batch
            using var handler = new CannedJsonHandler(
                $$"""
                {
                  "currentPage": 0,
                  "elements": [
                    {
                      "id": "videoWithoutBatch",
                      "batchId": null,
                      "creationDateTime": "2023-05-01T10:00:00+00:00",
                      "lastValidManifest": null,
                      "ownerAddress": "{{OwnerAddress}}",
                      "totDownvotes": 0,
                      "totUpvotes": 0
                    },
                    {
                      "id": "videoWithBatch",
                      "batchId": "{{BatchId}}",
                      "creationDateTime": "2026-05-01T10:00:00+00:00",
                      "lastValidManifest": null,
                      "ownerAddress": "{{OwnerAddress}}",
                      "totDownvotes": 0,
                      "totUpvotes": 0
                    }
                  ],
                  "maxPage": 0,
                  "pageSize": 100,
                  "totalElements": 2
                }
                """);
            using var httpClient = new HttpClient(handler);
            var indexClient = new EthernaUserIndexClient(
                Mock.Of<IEthernaOpenIdConnectClient>(),
                new Uri("https://index.example/"),
                httpClient);

            // Action.
            var result = await indexClient.GetVideosByOwnerAsync(
                OwnerAddress,
                cancellationToken: TestContext.Current.CancellationToken);

            // Assert.
            var videos = result.Elements.ToArray();
            Assert.Equal(["videoWithoutBatch", "videoWithBatch"], videos.Select(v => v.Id));
            Assert.Null(videos[0].BatchId);
            Assert.Equal(PostageBatchId.FromString(BatchId), videos[1].BatchId);
        }
    }
}
