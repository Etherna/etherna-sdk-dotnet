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

using Etherna.Sdk.Tools.UniversalFiles;
using Etherna.Sdk.Tools.UniversalFiles.Extensions;
using Etherna.Sdk.Tools.Video.Models;
using Etherna.SwarmSdk;
using Etherna.SwarmSdk.Hashing;
using Etherna.SwarmSdk.Hashing.Pipeline;
using Etherna.SwarmSdk.Hashing.Postage;
using Etherna.SwarmSdk.Hashing.Signer;
using Etherna.SwarmSdk.Manifest;
using Etherna.SwarmSdk.Models;
using Etherna.SwarmSdk.Services;
using Etherna.SwarmSdk.Stores;
using Microsoft.Extensions.Logging;
using Moq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Etherna.Sdk.Tools.Video.Services
{
    public class VideoManifestServiceTest
    {
        // Classes.
        public class ParseManifestTestElement(
            Func<IChunkStore, Task<SwarmReference>> uploadContentsAsync,
            PublishedVideoManifest expectedManifest)
        {
            public Func<IChunkStore, Task<SwarmReference>> UploadContentsAsync { get; } = uploadContentsAsync;
            public PublishedVideoManifest ExpectedManifest { get; } = expectedManifest;
        }

        public class ValidateManifestTestElement(
            int majorVersion,
            Action<JsonObject, JsonObject> alterDocuments,
            params ValidationError[] expectedErrors)
        {
            /// <summary>
            /// Alters the preview and the details of a valid manifest, the same document for a v1 one
            /// </summary>
            public Action<JsonObject, JsonObject> AlterDocuments { get; } = alterDocuments;
            public IEnumerable<ValidationError> ExpectedErrors { get; } = expectedErrors;
            public int MajorVersion { get; } = majorVersion;
        }

        // Data.
        public static IEnumerable<object[]> ParseManifestTests
        {
            get
            {
                var tests = new List<ParseManifestTestElement>();
                
                //v3.0, with the batch id of a 2.x in its details, ignored as any field the version doesn't have. The Hls
                //source lists the variants of its master playlist, with their codecs when it declares them
                {
                    tests.Add(new(
                        async chunkStore =>
                        {
                            var manifest = BuildNewManifestHelper(chunkStore);
                            AddRootFileToManifestHelper(manifest, "preview", await UploadStringFileHelper(
                                """{"v":"3.0","title":"I'm a title","createdAt":1724285934,"updatedAt":1724285934,"ownerAddress":"0x6163C4b8264a03CCAc412B83cbD1B551B6c6C246","duration":587,"thumbnail":{"aspectRatio":1.7777778,"blurhash":"UEENPeIpX=w=f*j[ngRktTj=adtSaKjYo#R*","sources":[{"width":480,"type":"jpeg","path":"thumb/270.jpg"},{"width":960,"type":"jpeg","path":"thumb/540.jpg"}]}}""", chunkStore));
                            AddFileToManifestHelper(manifest, "details", await UploadStringFileHelper(
                                """{"description":"my description","aspectRatio":1.7777778,"batchId":"9d4d4e923cc054a94f7884772f5f4e588be0c3ec10c3ec397b64c7307c4c3336","personalData":"{\u0022v\u0022:\u00221\u0022,\u0022cliName\u0022:\u0022EthernaImporter\u0022,\u0022cliV\u0022:\u00220.3.9.0\u0022,\u0022srcName\u0022:\u0022youtube\u0022,\u0022srcVId\u0022:\u00225a7ace3d1c209f7f1982fa4ed0113d8fb35bdbf2698761cb4f8da276bbef3993\u0022}","sources":[{"type":"hls","path":"sources/hls/master.m3u8","size":7425,"variants":[{"path":"sources/hls/480p/playlist.m3u8","quality":"480p","codecs":"avc1.4d401e,mp4a.40.2","size":4100},{"path":"sources/hls/360p/playlist.m3u8","quality":"360p","size":2900}],"audio":[]}],"captions":[{"label":"Arabic","lang":"ar","path":"captions/0.vtt"},{"label":"Bulgarian","lang":"bg","path":"captions/1.vtt"},{"label":"Catalan","lang":"ca","path":"captions/2.vtt"}]}""", chunkStore));
                            AddFileToManifestHelper(manifest, "sources/hls/master.m3u8", "0000000000000000000000000000000000000000000000000000000000000012");
                            AddFileToManifestHelper(manifest, "sources/hls/480p/playlist.m3u8", await UploadStringFileHelper(
                                """
                                #EXTM3U
                                #EXT-X-VERSION:3
                                #EXT-X-TARGETDURATION:13
                                #EXT-X-MEDIA-SEQUENCE:0
                                #EXT-X-PLAYLIST-TYPE:VOD
                                #EXTINF:9.800000,
                                0.ts
                                #EXTINF:10.000000,
                                1.ts
                                #EXTINF:10.000000,
                                2.ts
                                #EXT-X-ENDLIST
                                """, chunkStore));
                            AddFileToManifestHelper(manifest, "sources/hls/480p/0.ts", "0000000000000000000000000000000000000000000000000000000000000001");
                            AddFileToManifestHelper(manifest, "sources/hls/480p/1.ts", "0000000000000000000000000000000000000000000000000000000000000002");
                            AddFileToManifestHelper(manifest, "sources/hls/480p/2.ts", "0000000000000000000000000000000000000000000000000000000000000003");
                            AddFileToManifestHelper(manifest, "sources/hls/360p/playlist.m3u8", await UploadStringFileHelper(
                                """
                                #EXTM3U
                                #EXT-X-VERSION:3
                                #EXT-X-TARGETDURATION:14
                                #EXT-X-MEDIA-SEQUENCE:0
                                #EXT-X-PLAYLIST-TYPE:VOD
                                #EXTINF:9.800000,
                                0.ts
                                #EXTINF:10.000000,
                                1.ts
                                #EXTINF:10.000000,
                                2.ts
                                #EXT-X-ENDLIST
                                """, chunkStore));
                            AddFileToManifestHelper(manifest, "sources/hls/360p/0.ts", "0000000000000000000000000000000000000000000000000000000000000004");
                            AddFileToManifestHelper(manifest, "sources/hls/360p/1.ts", "0000000000000000000000000000000000000000000000000000000000000005");
                            AddFileToManifestHelper(manifest, "sources/hls/360p/2.ts", "0000000000000000000000000000000000000000000000000000000000000006");
                            AddFileToManifestHelper(manifest, "thumb/270.jpg", "0000000000000000000000000000000000000000000000000000000000000010");
                            AddFileToManifestHelper(manifest, "thumb/540.jpg", "0000000000000000000000000000000000000000000000000000000000000011");
                            AddFileToManifestHelper(manifest, "captions/0.vtt", "0000000000000000000000000000000000000000000000000000000000000007");
                            AddFileToManifestHelper(manifest, "captions/1.vtt", "0000000000000000000000000000000000000000000000000000000000000008");
                            AddFileToManifestHelper(manifest, "captions/2.vtt", "0000000000000000000000000000000000000000000000000000000000000009");

                            return (await manifest.GetReferenceAsync(new Hasher()).ConfigureAwait(false)).Hash;
                        },
                        new PublishedVideoManifest(
                            "8b6e2fc7b55d1d30c932677267b3806faaf715bffddceabcacba80a55a69db86", 
                            VideoManifest.BuildManifestV3(
                                1.7777778f,
                                DateTimeOffset.Parse("8/22/2024 12:18:54 AM +00:00"),
                                "my description",
                                TimeSpan.FromSeconds(587),
                                false,
                                "I'm a title",
                                "0x6163C4b8264a03CCAc412B83cbD1B551B6c6C246",
                                """{"v":"1","cliName":"EthernaImporter","cliV":"0.3.9.0","srcName":"youtube","srcVId":"5a7ace3d1c209f7f1982fa4ed0113d8fb35bdbf2698761cb4f8da276bbef3993"}""",
                                [
                                    new VideoManifestVideoSource(
                                        "master.m3u8",
                                        VideoType.Hls,
                                        null,
                                        7425,
                                        [
                                            new VideoManifestVideoSourceVariant("480p/playlist.m3u8", "480p", "avc1.4d401e,mp4a.40.2", 4100),
                                            new VideoManifestVideoSourceVariant("360p/playlist.m3u8", "360p", null, 2900)
                                        ],
                                        [],
                                        [],
                                        null)
                                ],
                                new VideoManifestImage(
                                    1.7777778f,
                                    "UEENPeIpX=w=f*j[ngRktTj=adtSaKjYo#R*",
                                    [
                                        new VideoManifestImageSource(
                                            "270.jpg",
                                            ImageType.Jpeg,
                                            480,
                                            null),
                                        new VideoManifestImageSource(
                                            "540.jpg",
                                            ImageType.Jpeg,
                                            960,
                                            null)
                                    ]),
                                [
                                    new VideoManifestCaptionSource(
                                        "Arabic",
                                        "ar",
                                        "0.vtt",
                                        null),
                                    new VideoManifestCaptionSource(
                                        "Bulgarian",
                                        "bg",
                                        "1.vtt",
                                        null),
                                    new VideoManifestCaptionSource(
                                        "Catalan",
                                        "ca",
                                        "2.vtt",
                                        null)
                                ],
                                DateTimeOffset.Parse("8/22/2024 12:18:54 AM +00:00")),
                            [],
                            new Version(3, 0))));
                }
                
                //v3.0, of a content of audio alone: no aspect ratio, and an Hls source that lists no variants, and
                //its audio streams with their codecs when it knows them. The preview tells it too
                {
                    tests.Add(new(
                        async chunkStore =>
                        {
                            var manifest = BuildNewManifestHelper(chunkStore);
                            AddRootFileToManifestHelper(manifest, "preview", await UploadStringFileHelper(
                                """{"v":"3.0","title":"I'm a song","createdAt":1724285934,"ownerAddress":"0x6163C4b8264a03CCAc412B83cbD1B551B6c6C246","duration":212,"thumbnail":{"aspectRatio":1,"blurhash":"UEENPeIpX=w=f*j[ngRktTj=adtSaKjYo#R*","sources":[{"width":480,"type":"jpeg","path":"thumb/480.jpg"}]},"audioOnly":true}""", chunkStore));
                            AddFileToManifestHelper(manifest, "details", await UploadStringFileHelper(
                                """{"description":"my description","sources":[{"type":"hls","path":"sources/hls/master.m3u8","size":9500,"variants":[],"audio":[{"path":"sources/hls/aac/playlist.m3u8","codecs":"mp4a.40.2","size":3000},{"path":"sources/hls/flac/playlist.m3u8","codecs":"flac","size":6000},{"path":"sources/hls/it/playlist.m3u8","size":500}]}]}""", chunkStore));
                            AddFileToManifestHelper(manifest, "sources/hls/master.m3u8", "0000000000000000000000000000000000000000000000000000000000000012");
                            AddFileToManifestHelper(manifest, "thumb/480.jpg", "0000000000000000000000000000000000000000000000000000000000000010");

                            return (await manifest.GetReferenceAsync(new Hasher()).ConfigureAwait(false)).Hash;
                        },
                        new PublishedVideoManifest(
                            "4816be7223641eb5ee4198d9f04e1596b35b46a16de7b12407fad70d66083b00",
                            VideoManifest.BuildManifestV3(
                                null,
                                DateTimeOffset.Parse("8/22/2024 12:18:54 AM +00:00"),
                                "my description",
                                TimeSpan.FromSeconds(212),
                                false,
                                "I'm a song",
                                "0x6163C4b8264a03CCAc412B83cbD1B551B6c6C246",
                                null,
                                [
                                    new VideoManifestVideoSource(
                                        "master.m3u8",
                                        VideoType.Hls,
                                        null,
                                        9500,
                                        [],
                                        [
                                            new VideoManifestVideoSourceAudio("aac/playlist.m3u8", "mp4a.40.2", 3000),
                                            new VideoManifestVideoSourceAudio("flac/playlist.m3u8", "flac", 6000),
                                            new VideoManifestVideoSourceAudio("it/playlist.m3u8", null, 500)
                                        ],
                                        [],
                                        null)
                                ],
                                new VideoManifestImage(
                                    1,
                                    "UEENPeIpX=w=f*j[ngRktTj=adtSaKjYo#R*",
                                    [
                                        new VideoManifestImageSource(
                                            "480.jpg",
                                            ImageType.Jpeg,
                                            480,
                                            null)
                                    ]),
                                []),
                            [],
                            new Version(3, 0))));
                }

                //v2.1
                {
                    tests.Add(new(
                        async chunkStore =>
                        {
                            var manifest = BuildNewManifestHelper(chunkStore);
                            AddRootFileToManifestHelper(manifest, "preview", await UploadStringFileHelper(
                                """{"v":"2.1","title":"I'm a title","createdAt":1724285934,"updatedAt":1724285934,"ownerAddress":"0x6163C4b8264a03CCAc412B83cbD1B551B6c6C246","duration":587,"thumbnail":{"aspectRatio":1.7777778,"blurhash":"UEENPeIpX=w=f*j[ngRktTj=adtSaKjYo#R*","sources":[{"width":480,"type":"jpeg","path":"thumb/270.jpg"},{"width":960,"type":"jpeg","path":"thumb/540.jpg"}]}}""", chunkStore));
                            AddFileToManifestHelper(manifest, "details", await UploadStringFileHelper(
                                """{"description":"my description","aspectRatio":1.7777778,"batchId":"9d4d4e923cc054a94f7884772f5f4e588be0c3ec10c3ec397b64c7307c4c3336","personalData":"{\u0022v\u0022:\u00221\u0022,\u0022cliName\u0022:\u0022EthernaImporter\u0022,\u0022cliV\u0022:\u00220.3.9.0\u0022,\u0022srcName\u0022:\u0022youtube\u0022,\u0022srcVId\u0022:\u00225a7ace3d1c209f7f1982fa4ed0113d8fb35bdbf2698761cb4f8da276bbef3993\u0022}","sources":[{"type":"hls","path":"sources/hls/master.m3u8","size":0},{"type":"hls","quality":"480p","path":"sources/hls/480p/playlist.m3u8","size":2471},{"type":"hls","quality":"360p","path":"sources/hls/360p/playlist.m3u8","size":2448}],"captions":[{"label":"Arabic","lang":"ar","path":"captions/0.vtt"},{"label":"Bulgarian","lang":"bg","path":"captions/1.vtt"},{"label":"Catalan","lang":"ca","path":"captions/2.vtt"}]}""", chunkStore));
                            AddFileToManifestHelper(manifest, "sources/hls/master.m3u8", "0000000000000000000000000000000000000000000000000000000000000012");
                            AddFileToManifestHelper(manifest, "sources/hls/480p/playlist.m3u8", await UploadStringFileHelper(
                                """
                                #EXTM3U
                                #EXT-X-VERSION:3
                                #EXT-X-TARGETDURATION:13
                                #EXT-X-MEDIA-SEQUENCE:0
                                #EXT-X-PLAYLIST-TYPE:VOD
                                #EXTINF:9.800000,
                                0.ts
                                #EXTINF:10.000000,
                                1.ts
                                #EXTINF:10.000000,
                                2.ts
                                #EXT-X-ENDLIST
                                """, chunkStore));
                            AddFileToManifestHelper(manifest, "sources/hls/480p/0.ts", "0000000000000000000000000000000000000000000000000000000000000001");
                            AddFileToManifestHelper(manifest, "sources/hls/480p/1.ts", "0000000000000000000000000000000000000000000000000000000000000002");
                            AddFileToManifestHelper(manifest, "sources/hls/480p/2.ts", "0000000000000000000000000000000000000000000000000000000000000003");
                            AddFileToManifestHelper(manifest, "sources/hls/360p/playlist.m3u8", await UploadStringFileHelper(
                                """
                                #EXTM3U
                                #EXT-X-VERSION:3
                                #EXT-X-TARGETDURATION:14
                                #EXT-X-MEDIA-SEQUENCE:0
                                #EXT-X-PLAYLIST-TYPE:VOD
                                #EXTINF:9.800000,
                                0.ts
                                #EXTINF:10.000000,
                                1.ts
                                #EXTINF:10.000000,
                                2.ts
                                #EXT-X-ENDLIST
                                """, chunkStore));
                            AddFileToManifestHelper(manifest, "sources/hls/360p/0.ts", "0000000000000000000000000000000000000000000000000000000000000004");
                            AddFileToManifestHelper(manifest, "sources/hls/360p/1.ts", "0000000000000000000000000000000000000000000000000000000000000005");
                            AddFileToManifestHelper(manifest, "sources/hls/360p/2.ts", "0000000000000000000000000000000000000000000000000000000000000006");
                            AddFileToManifestHelper(manifest, "thumb/270.jpg", "0000000000000000000000000000000000000000000000000000000000000010");
                            AddFileToManifestHelper(manifest, "thumb/540.jpg", "0000000000000000000000000000000000000000000000000000000000000011");
                            AddFileToManifestHelper(manifest, "captions/0.vtt", "0000000000000000000000000000000000000000000000000000000000000007");
                            AddFileToManifestHelper(manifest, "captions/1.vtt", "0000000000000000000000000000000000000000000000000000000000000008");
                            AddFileToManifestHelper(manifest, "captions/2.vtt", "0000000000000000000000000000000000000000000000000000000000000009");

                            return (await manifest.GetReferenceAsync(new Hasher()).ConfigureAwait(false)).Hash;
                        },
                        new PublishedVideoManifest(
                            "845238e3bd8110f88709768946394b8bcf562f0f0253c3c39df1cacaf3800ddd", 
                            VideoManifest.BuildManifestV2(
                                1.7777778f,
                                DateTimeOffset.Parse("8/22/2024 12:18:54 AM +00:00"),
                                "my description",
                                TimeSpan.FromSeconds(587),
                                "I'm a title",
                                "0x6163C4b8264a03CCAc412B83cbD1B551B6c6C246",
                                """{"v":"1","cliName":"EthernaImporter","cliV":"0.3.9.0","srcName":"youtube","srcVId":"5a7ace3d1c209f7f1982fa4ed0113d8fb35bdbf2698761cb4f8da276bbef3993"}""",
                                [
                                    new VideoManifestVideoSource(
                                        "master.m3u8",
                                        VideoType.Hls,
                                        null,
                                        0,
                                        [],
                                        [],
                                        [],
                                        null),
                                    new VideoManifestVideoSource(
                                        "480p/playlist.m3u8",
                                        VideoType.Hls,
                                        "480p",
                                        2471,
                                        [],
                                        [],
                                        [],
                                        null),
                                    new VideoManifestVideoSource(
                                        "360p/playlist.m3u8",
                                        VideoType.Hls,
                                        "360p",
                                        2448,
                                        [],
                                        [],
                                        [],
                                        null)
                                ],
                                new VideoManifestImage(
                                    1.7777778f,
                                    "UEENPeIpX=w=f*j[ngRktTj=adtSaKjYo#R*",
                                    [
                                        new VideoManifestImageSource(
                                            "270.jpg",
                                            ImageType.Jpeg,
                                            480,
                                            null),
                                        new VideoManifestImageSource(
                                            "540.jpg",
                                            ImageType.Jpeg,
                                            960,
                                            null)
                                    ]),
                                [
                                    new VideoManifestCaptionSource(
                                        "Arabic",
                                        "ar",
                                        "0.vtt",
                                        null),
                                    new VideoManifestCaptionSource(
                                        "Bulgarian",
                                        "bg",
                                        "1.vtt",
                                        null),
                                    new VideoManifestCaptionSource(
                                        "Catalan",
                                        "ca",
                                        "2.vtt",
                                        null)
                                ],
                                DateTimeOffset.Parse("8/22/2024 12:18:54 AM +00:00")),
                            [],
                            new Version(2, 1))));
                }
                
                //v2.0
                {
                    tests.Add(new(
                        async chunkStore =>
                        {
                            var manifest = BuildNewManifestHelper(chunkStore);
                            AddRootFileToManifestHelper(manifest, "preview", await UploadStringFileHelper(
                                """{"v":"2.0","title":"I'm a title","createdAt":1724285934,"updatedAt":1724285934,"ownerAddress":"0x6163C4b8264a03CCAc412B83cbD1B551B6c6C246","duration":587,"thumbnail":{"aspectRatio":1.7777778,"blurhash":"UEENPeIpX=w=f*j[ngRktTj=adtSaKjYo#R*","sources":[{"width":480,"type":"jpeg","path":"thumb/270.jpg"},{"width":960,"type":"jpeg","path":"thumb/540.jpg"}]}}""", chunkStore));
                            AddFileToManifestHelper(manifest, "details", await UploadStringFileHelper(
                                """{"description":"my description","aspectRatio":1.7777778,"batchId":"9d4d4e923cc054a94f7884772f5f4e588be0c3ec10c3ec397b64c7307c4c3336","personalData":"{\u0022v\u0022:\u00221\u0022,\u0022cliName\u0022:\u0022EthernaImporter\u0022,\u0022cliV\u0022:\u00220.3.9.0\u0022,\u0022srcName\u0022:\u0022youtube\u0022,\u0022srcVId\u0022:\u00225a7ace3d1c209f7f1982fa4ed0113d8fb35bdbf2698761cb4f8da276bbef3993\u0022}","sources":[{"type":"hls","path":"sources/hls/master.m3u8","size":0},{"type":"hls","quality":"480p","path":"sources/hls/480p/playlist.m3u8","size":2471},{"type":"hls","quality":"360p","path":"sources/hls/360p/playlist.m3u8","size":2448}]}""", chunkStore));
                            AddFileToManifestHelper(manifest, "sources/hls/master.m3u8", "0000000000000000000000000000000000000000000000000000000000000012");
                            AddFileToManifestHelper(manifest, "sources/hls/480p/playlist.m3u8", await UploadStringFileHelper(
                                """
                                #EXTM3U
                                #EXT-X-VERSION:3
                                #EXT-X-TARGETDURATION:13
                                #EXT-X-MEDIA-SEQUENCE:0
                                #EXT-X-PLAYLIST-TYPE:VOD
                                #EXTINF:9.800000,
                                0.ts
                                #EXTINF:10.000000,
                                1.ts
                                #EXTINF:10.000000,
                                2.ts
                                #EXT-X-ENDLIST
                                """, chunkStore));
                            AddFileToManifestHelper(manifest, "sources/hls/480p/0.ts", "0000000000000000000000000000000000000000000000000000000000000001");
                            AddFileToManifestHelper(manifest, "sources/hls/480p/1.ts", "0000000000000000000000000000000000000000000000000000000000000002");
                            AddFileToManifestHelper(manifest, "sources/hls/480p/2.ts", "0000000000000000000000000000000000000000000000000000000000000003");
                            AddFileToManifestHelper(manifest, "sources/hls/360p/playlist.m3u8", await UploadStringFileHelper(
                                """
                                #EXTM3U
                                #EXT-X-VERSION:3
                                #EXT-X-TARGETDURATION:14
                                #EXT-X-MEDIA-SEQUENCE:0
                                #EXT-X-PLAYLIST-TYPE:VOD
                                #EXTINF:9.800000,
                                0.ts
                                #EXTINF:10.000000,
                                1.ts
                                #EXTINF:10.000000,
                                2.ts
                                #EXT-X-ENDLIST
                                """, chunkStore));
                            AddFileToManifestHelper(manifest, "sources/hls/360p/0.ts", "0000000000000000000000000000000000000000000000000000000000000004");
                            AddFileToManifestHelper(manifest, "sources/hls/360p/1.ts", "0000000000000000000000000000000000000000000000000000000000000005");
                            AddFileToManifestHelper(manifest, "sources/hls/360p/2.ts", "0000000000000000000000000000000000000000000000000000000000000006");
                            AddFileToManifestHelper(manifest, "thumb/270.jpg", "0000000000000000000000000000000000000000000000000000000000000010");
                            AddFileToManifestHelper(manifest, "thumb/540.jpg", "0000000000000000000000000000000000000000000000000000000000000011");

                            return (await manifest.GetReferenceAsync(new Hasher()).ConfigureAwait(false)).Hash;
                        },
                        new PublishedVideoManifest(
                            "1e43dd2d93290662dc37598b2d12ce1e3ac39f85f07195087f593a768c69b4c1",
                            VideoManifest.BuildManifestV2(
                                1.7777778f,
                                DateTimeOffset.Parse("8/22/2024 12:18:54 AM +00:00"),
                                "my description",
                                TimeSpan.FromSeconds(587),
                                "I'm a title",
                                "0x6163C4b8264a03CCAc412B83cbD1B551B6c6C246",
                                """{"v":"1","cliName":"EthernaImporter","cliV":"0.3.9.0","srcName":"youtube","srcVId":"5a7ace3d1c209f7f1982fa4ed0113d8fb35bdbf2698761cb4f8da276bbef3993"}""",
                                [
                                    new VideoManifestVideoSource(
                                        "master.m3u8",
                                        VideoType.Hls,
                                        null,
                                        0,
                                        [],
                                        [],
                                        [],
                                        null),
                                    new VideoManifestVideoSource(
                                        "480p/playlist.m3u8",
                                        VideoType.Hls,
                                        "480p",
                                        2471,
                                        [],
                                        [],
                                        [],
                                        null),
                                    new VideoManifestVideoSource(
                                        "360p/playlist.m3u8",
                                        VideoType.Hls,
                                        "360p",
                                        2448,
                                        [],
                                        [],
                                        [],
                                        null)
                                ],
                                new VideoManifestImage(
                                    1.7777778f,
                                    "UEENPeIpX=w=f*j[ngRktTj=adtSaKjYo#R*",
                                    [
                                        new VideoManifestImageSource(
                                            "270.jpg",
                                            ImageType.Jpeg,
                                            480,
                                            null),
                                        new VideoManifestImageSource(
                                            "540.jpg",
                                            ImageType.Jpeg,
                                            960,
                                            null)
                                    ]),
                                [],
                                DateTimeOffset.Parse("8/22/2024 12:18:54 AM +00:00")),
                            [],
                            new Version(2, 0))));
                }
                
                //v1.1
                {
                    tests.Add(new(
                        async chunkStore =>
                        {
                            var manifest = BuildNewManifestHelper(chunkStore);
                            AddRootFileToManifestHelper(manifest, "manifest", await UploadStringFileHelper(
                                """{"v":"1.1","title":"title 3","description":"test!!!","duration":19,"originalQuality":"1954p","ownerAddress":"0x6163C4b8264a03CCAc412B83cbD1B551B6c6C246","createdAt":1660397733617,"updatedAt":1660397733617,"thumbnail":{"blurhash":"UTHoa;-VEVO=??v]SlOu2ep0slR:kisia*bJ","aspectRatio":1.7777777777777777,"sources":{"720w":"5d69d94f1ffa17560a88abc4a99aa40b0cabe6012766f51e5c19193887adacb1","480w":"0b7425036143ed65932ac64cd6c4ddb4f2fd3e9bd51ed0f13bd406926c45c325"}},"sources":[{"reference":"e44671417466df08d3b67d74a081021ab2bba70224fc0d6e4d00c35d80328c6c","quality":"1954p","size":3739997,"bitrate":1574736}],"batchId":"5d35cbf4cea6349c1f74340ce9f0befd7a60a17426508da7b205871d683a3a23"}""", chunkStore));
                
                            return (await manifest.GetReferenceAsync(new Hasher()).ConfigureAwait(false)).Hash;
                        },
                        new PublishedVideoManifest(
                            "8c831938f7f10cc57a8a68a55f473868324e0c3dafe9313bfd70f4343abedb91",
                            VideoManifest.BuildManifestV1(
                                1.7777777777777777f,
                                DateTimeOffset.Parse("8/13/2022 1:35:33.617 PM +00:00"),
                                "test!!!",
                                TimeSpan.FromSeconds(19),
                                "title 3",
                                "0x6163C4b8264a03CCAc412B83cbD1B551B6c6C246",
                                personalData: null,
                                [
                                    new VideoManifestVideoSource(
                                        "1954p.mp4",
                                        VideoType.Mp4,
                                        "1954p",
                                        3739997,
                                        [],
                                        [],
                                        [],
                                        "e44671417466df08d3b67d74a081021ab2bba70224fc0d6e4d00c35d80328c6c")
                                ],
                                new VideoManifestImage(
                                    1.7777777777777777f,
                                    "UTHoa;-VEVO=??v]SlOu2ep0slR:kisia*bJ",
                                    [
                                        new VideoManifestImageSource(
                                            "720.jpg",
                                            ImageType.Jpeg,
                                            720,
                                            "5d69d94f1ffa17560a88abc4a99aa40b0cabe6012766f51e5c19193887adacb1"),
                                        new VideoManifestImageSource(
                                            "480.jpg",
                                            ImageType.Jpeg,
                                            480,
                                            "0b7425036143ed65932ac64cd6c4ddb4f2fd3e9bd51ed0f13bd406926c45c325")
                                    ]),
                                updatedAt: DateTimeOffset.Parse("8/13/2022 1:35:33.617 PM +00:00")),
                            [],
                            new Version(1, 1))));
                }
                
                //v1.0
                {
                    tests.Add(new(
                        async chunkStore =>
                        {
                            var manifest = BuildNewManifestHelper(chunkStore);
                            AddRootFileToManifestHelper(manifest, "manifest", await UploadStringFileHelper(
                                """{"title":"Test 1","description":"desc","createdAt":1645091199100,"duration":18,"originalQuality":"720p","ownerAddress":"0x6163C4b8264a03CCAc412B83cbD1B551B6c6C246","thumbnail":{"blurhash":"UTHoa;-VEVO=??v]SlOu2ep0slR:kisia*bJ","aspectRatio":1.7777777777777777,"sources":{"720w":"5d69d94f1ffa17560a88abc4a99aa40b0cabe6012766f51e5c19193887adacb1","480w":"0b7425036143ed65932ac64cd6c4ddb4f2fd3e9bd51ed0f13bd406926c45c325"}},"sources":[{"quality":"720p","reference":"94f4fcb1a902597c2bc53c5b48637af952a99328ec299f33e129740818a9e302","size":448350,"bitrate":216398}],"v":"1.0"}""", chunkStore));
                
                            return (await manifest.GetReferenceAsync(new Hasher()).ConfigureAwait(false)).Hash;
                        },
                        new PublishedVideoManifest(
                            "4a6dc04a9c07b9987ae18e3e8ea3185e828efdce9e27ea30ad644b762b531cb4",
                            VideoManifest.BuildManifestV1(
                                1.7777777777777777f,
                                DateTimeOffset.Parse("2/17/2022 9:46:39.100 AM +00:00"),
                                "desc",
                                TimeSpan.FromSeconds(18),
                                "Test 1",
                                "0x6163C4b8264a03CCAc412B83cbD1B551B6c6C246",
                                personalData: null,
                                [
                                    new VideoManifestVideoSource(
                                        "720p.mp4",
                                        VideoType.Mp4,
                                        "720p",
                                        448350,
                                        [],
                                        [],
                                        [],
                                        "94f4fcb1a902597c2bc53c5b48637af952a99328ec299f33e129740818a9e302")
                                ],
                                new VideoManifestImage(
                                    1.7777777777777777f,
                                    "UTHoa;-VEVO=??v]SlOu2ep0slR:kisia*bJ",
                                    [
                                        new VideoManifestImageSource(
                                            "720.jpg",
                                            ImageType.Jpeg,
                                            720,
                                            "5d69d94f1ffa17560a88abc4a99aa40b0cabe6012766f51e5c19193887adacb1"),
                                        new VideoManifestImageSource(
                                            "480.jpg",
                                            ImageType.Jpeg,
                                            480,
                                            "0b7425036143ed65932ac64cd6c4ddb4f2fd3e9bd51ed0f13bd406926c45c325")
                                    ]),
                                updatedAt: null),
                            [],
                            new Version(1, 0))));
                }

                return tests.Select(t => new object[] { t });
            }
        }

        public static IEnumerable<object[]> ValidateManifestTests
        {
            get
            {
                var outOfRangeError = new ValidationError(ValidationErrorType.JsonConvert, "A date or the duration is out of range");
                var tests = new List<ValidateManifestTestElement>();

                //rules of every version
                foreach (var version in new[] { 1, 2, 3 })
                    tests.AddRange([
                        new(version, (preview, details) =>
                        {
                            preview["title"] = new string('t', 200);
                            details["description"] = new string('d', 5000);
                            details["personalData"] = new string('p', 200);
                        }),
                        new(version, (preview, _) => preview["title"] = new string('t', 201),
                            new ValidationError(ValidationErrorType.InvalidTitle, "Title is too long: 201 characters, the limit is 200")),
                        new(version, (_, details) => details["description"] = new string('d', 5001),
                            new ValidationError(ValidationErrorType.InvalidDescription, "Description is too long: 5001 characters, the limit is 5000")),
                        new(version, (_, details) => details["personalData"] = new string('p', 201),
                            new ValidationError(ValidationErrorType.InvalidPersonalData, "Personal data is too long: 201 characters, the limit is 200")),
                        new(version, (preview, details) =>
                            {
                                preview.Remove("title");
                                preview["duration"] = 0;
                                details.Remove("description");
                                details.Remove("sources");
                            },
                            new ValidationError(ValidationErrorType.MissingDuration),
                            new ValidationError(ValidationErrorType.MissingTitle),
                            new ValidationError(ValidationErrorType.MissingDescription),
                            new ValidationError(ValidationErrorType.InvalidVideoSource, "Missing sources")),
                        new(version, (_, details) => details["sources"] = new JsonArray(),
                            new ValidationError(ValidationErrorType.InvalidVideoSource, "Missing sources")),
                        new(version, (preview, _) => preview["createdAt"] = 1720111542000000, outOfRangeError),
                        new(version, (preview, _) => preview["updatedAt"] = 1720111542000000, outOfRangeError),
                        new(version, (preview, _) => preview["duration"] = 999999999999999, outOfRangeError),
                        new(version, (preview, _) => preview["ownerAddress"] = "wrong",
                            new ValidationError(ValidationErrorType.JsonConvert, $"The {(version == 1 ? "manifest" : "preview manifest")} has an invalid value at $.ownerAddress")),
                        new(version, (preview, _) => preview["title"] = 5,
                            new ValidationError(ValidationErrorType.JsonConvert, $"The {(version == 1 ? "manifest" : "preview manifest")} has an invalid value at $.title")),
                        new(version, (_, details) => details["sources"] = new JsonArray((JsonNode?)null),
                            new ValidationError(ValidationErrorType.InvalidVideoSource, "Video source is null"))
                    ]);

                //a v1 manifest can have no creation date, and refers its contents directly
                tests.AddRange([
                    new(1, (preview, _) => preview.Remove("createdAt")),
                    new(1, (_, details) => details["sources"]![0]!["reference"] = null,
                        new ValidationError(ValidationErrorType.InvalidVideoSource, "Invalid reference")),
                    new(1, (preview, _) => preview["thumbnail"] = JsonNode.Parse("""{"aspectRatio":1.5,"blurhash":"blurhash","sources":{"720w":null}}"""),
                        new ValidationError(ValidationErrorType.InvalidThumbnailSource, "Thumbnail has an invalid reference"))
                ]);

                //rules of v2 and v3
                foreach (var version in new[] { 2, 3 })
                    tests.AddRange([
                        new(version, (preview, _) => preview.Remove("createdAt"),
                            new ValidationError(ValidationErrorType.MissingManifestCreationTime)),
                        new(version, (_, details) => details.Remove("aspectRatio"),
                            new ValidationError(ValidationErrorType.InvalidAspectRatio)),
                        new(version, (_, details) => details["captions"]![0]!.AsObject().Remove("path"),
                            new ValidationError(ValidationErrorType.JsonConvert, "Caption has empty path")),
                        new(version, (_, details) => details["sources"]![0]!["type"] = "foo",
                            new ValidationError(ValidationErrorType.InvalidVideoSource, "Video source has unknown type")),
                        new(version, (preview, _) => preview["thumbnail"]!["sources"]![0]!.AsObject().Remove("path"),
                            new ValidationError(ValidationErrorType.InvalidThumbnailSource, "Thumbnail has empty path")),
                        new(version, (preview, _) => preview["thumbnail"]!["sources"]![0]!["type"] = "foo",
                            new ValidationError(ValidationErrorType.InvalidThumbnailSource, "Thumbnail has unknown type")),
                        new(version, (_, details) => details["personalData"] = 5,
                            new ValidationError(ValidationErrorType.JsonConvert, "The details manifest has an invalid value at $.personalData")),
                        new(version, (_, details) => details["captions"] = new JsonArray((JsonNode?)null),
                            new ValidationError(ValidationErrorType.JsonConvert, "Caption is null")),
                        new(version, (preview, _) => preview["thumbnail"]!["sources"] = new JsonArray((JsonNode?)null),
                            new ValidationError(ValidationErrorType.InvalidThumbnailSource, "Thumbnail source is null"))
                    ]);

                //the sources of an Hls video: the one without size is the master playlist of a v2 manifest, and the
                //only Hls source of a v3 one, whatever the case of its type
                tests.Add(new(
                    2,
                    (_, details) => details["sources"] = JsonNode.Parse(
                        """[{"type":"hls","path":"sources/hls/a.m3u8","size":0},{"type":"hls","path":"sources/hls/b.m3u8","size":0}]"""),
                    new ValidationError(ValidationErrorType.InvalidVideoSource, "More than one video source has 0 size")));
                tests.Add(new(
                    3,
                    (_, details) => details["sources"] = JsonNode.Parse(
                        """
                        [
                            {"type":"hls","path":"sources/hls/a.m3u8","size":1,"variants":[{"path":"sources/hls/a/playlist.m3u8","quality":"720p","size":1}]},
                            {"type":"HLS","path":"sources/hls/b.m3u8","size":1,"variants":[{"path":"sources/hls/b/playlist.m3u8","quality":"720p","size":1}]}
                        ]
                        """),
                    new ValidationError(ValidationErrorType.InvalidVideoSource, "More than one Hls video source")));
                tests.Add(new(
                    3,
                    (_, details) => details["sources"] = JsonNode.Parse(
                        """[{"type":"hls","path":"sources/hls/a.m3u8","size":1,"variants":[null],"audio":[null]}]"""),
                    new ValidationError(ValidationErrorType.InvalidVideoSource, "Video variant is null"),
                    new ValidationError(ValidationErrorType.InvalidVideoSource, "Audio stream is null")));
                tests.Add(new(
                    3,
                    (_, details) => details["sources"] = JsonNode.Parse(
                        """[{"type":"hls","path":"sources/hls/a.m3u8","size":1,"variants":[],"audio":[]}]"""),
                    new ValidationError(ValidationErrorType.InvalidVideoSource, "Hls video source has neither variants nor audio streams")));

                //a content of audio alone, which only a v3 manifest tells: an Hls source with audio streams and no
                //variants, no aspect ratio, and a preview that tells it as the sources do. Read as an earlier version,
                //it is a video without its aspect ratio
                tests.AddRange([
                    new(3, AlterManifestDocumentsToAudioOnlyHelper),
                    new(2, AlterManifestDocumentsToAudioOnlyHelper,
                        new ValidationError(ValidationErrorType.InvalidAspectRatio)),
                    new(3, (preview, details) =>
                        {
                            AlterManifestDocumentsToAudioOnlyHelper(preview, details);
                            details["aspectRatio"] = 1.5;
                        },
                        new ValidationError(ValidationErrorType.InvalidAspectRatio)),
                    new(3, (preview, details) =>
                        {
                            AlterManifestDocumentsToAudioOnlyHelper(preview, details);
                            preview.Remove("audioOnly");
                        },
                        new ValidationError(ValidationErrorType.InvalidVideoSource, "The sources have the audio alone, and the preview doesn't tell it")),
                    new(3, (preview, _) => preview["audioOnly"] = true,
                        new ValidationError(ValidationErrorType.InvalidVideoSource, "The preview tells a content of audio alone, and a source has a video"))
                ]);

                //a v3 manifest has its thumbnail, which a v2 one can leave out
                tests.AddRange([
                    new(2, (preview, _) => preview.Remove("thumbnail")),
                    new(3, (preview, _) => preview.Remove("thumbnail"),
                        new ValidationError(ValidationErrorType.MissingThumbnail))
                ]);

                return tests.Select(t => new object[] { t });
            }
        }

        // Tests.
        [Fact]
        public async Task CreateCompactedVideoManifestChunksAsync()
        {
            // Setup.
            var videoManifestService = new VideoManifestService(new ChunkService());
            //three buckets out of four already hold a chunk of the batch
            var stampIssuer = new PostageStampIssuer(
                PostageBatch.MaxDepthInstance,
                buckets: new PostageBuckets(Enumerable.Range(0, PostageBuckets.BucketsSize)
                    .Select(bucketId => bucketId < PostageBuckets.BucketsSize / 4 * 3 ? 1u : 0u)
                    .ToArray()));
            var chunkDirectory = Directory.CreateTempSubdirectory();

            // Action.
            var result = await videoManifestService.CreateVideoManifestChunksAsync(
                BuildVideoManifestHelper(),
                chunkDirectory.FullName,
                postageStamper: new PostageStamper(new FakeSigner(), stampIssuer, new MemoryStampStore()),
                compactLevel: 64,
                cancellationToken: TestContext.Current.CancellationToken);

            // Assert.
            //every chunk is counted in the issuer, and goes to a bucket still empty
            Assert.Equal(Directory.GetFiles(chunkDirectory.FullName).Length, stampIssuer.Buckets.TotalChunks);
            Assert.Equal(1u, stampIssuer.Buckets.MaxBucketCollisions);
            //the compacted manifest is read as any other
            var publishedManifest = await videoManifestService.GetPublishedVideoManifestAsync(
                result,
                new LocalDirectoryChunkStore(chunkDirectory.FullName),
                TestContext.Current.CancellationToken);
            Assert.Empty(publishedManifest.ValidationErrors);
            Assert.Equal(
                ("I'm a title", "My description"),
                (publishedManifest.Manifest!.Title, publishedManifest.Manifest.Description));

            // Cleanup.
            Directory.Delete(chunkDirectory.FullName, true);
        }

        [Fact]
        public async Task CreateVideoManifestChunksAsync()
        {
            // Setup.
            var logger = new RecordingLogger<VideoManifestService>();
            var videoManifestService = new VideoManifestService(new ChunkService(), logger);
            var chunkDirectory = Directory.CreateTempSubdirectory();

            // Run.
            var result = await videoManifestService.CreateVideoManifestChunksAsync(
                BuildVideoManifestHelper(),
                chunkDirectory.FullName,
                cancellationToken: TestContext.Current.CancellationToken);
            
            // Assert.
            Assert.Equal("ec872dc50a7ad0d4624a0efdac653ade83ef8d438ece35211f89a8fe1712ff11", result);
            Assert.Equal(
                [
                    "032ba4a0e5b7aeb02cefb4e0efd6f54aeff07bcbb6323e2be7ffe8da079c6646.cac",
                    "07dd1e19bb24e6f12146828a41bb6799fd80a356622e0a3c93110d12ee53baac.cac",
                    "0cc878d32c96126d47f63fbe391114ee1438cd521146fc975dea1546d302b6c0.cac",
                    "57116afa95e1d14c66e82b66efcb0ea462c55710a30f7abfdabd944a1d5803e9.cac",
                    "5cef6a734095cefd902cad297645243b89c0da246e03fc56a7368b5797144ef5.cac",
                    "81a17d5c39b3a00e13362ffdc50eb88a9e79d6918a7afa4d9209bbf9054aaefc.cac",
                    "8504f2a107ca940beafc4ce2f6c9a9f0968c62a5b5893ff0e4e1e2983048d276.cac",
                    "a77d4ddecf530c8840af40b00204d3ea7f2773367718e6bcd9c6116f3a33fb74.cac",
                    "ec872dc50a7ad0d4624a0efdac653ade83ef8d438ece35211f89a8fe1712ff11.cac"
                ],
                Directory.GetFiles(chunkDirectory.FullName).Select(Path.GetFileName).Order());
            var logEvent = Assert.Single(logger.Events);
            Assert.Equal((LogLevel.Debug, "VideoManifestChunksCreated"), (logEvent.Level, logEvent.Name));
            Assert.Contains(result.ToString(), logEvent.Message, StringComparison.Ordinal);
            Assert.Contains(chunkDirectory.FullName, logEvent.Message, StringComparison.Ordinal);
            
            // Cleanup.
            Directory.Delete(chunkDirectory.FullName, true);
        }

        [Fact]
        public async Task CreateVideoManifestChunksAsyncCountsOnceTheChunksAnEarlierCallHasStamped()
        {
            // Setup.
            var videoManifestService = new VideoManifestService(new ChunkService());
            var postageStamper = new PostageStamper(
                new FakeSigner(),
                new PostageStampIssuer(PostageBatch.MaxDepthInstance),
                new MemoryStampStore());
            var chunkDirectory = Directory.CreateTempSubdirectory();

            // Action.
            //the same manifest written twice with the same stamper: its chunks are the ones of the first call
            await videoManifestService.CreateVideoManifestChunksAsync(
                BuildVideoManifestHelper(),
                chunkDirectory.FullName,
                postageStamper: postageStamper,
                cancellationToken: TestContext.Current.CancellationToken);
            await videoManifestService.CreateVideoManifestChunksAsync(
                BuildVideoManifestHelper(),
                chunkDirectory.FullName,
                postageStamper: postageStamper,
                cancellationToken: TestContext.Current.CancellationToken);

            // Assert.
            Assert.Equal(
                Directory.GetFiles(chunkDirectory.FullName).Length,
                postageStamper.StampIssuer.Buckets.TotalChunks);

            // Cleanup.
            Directory.Delete(chunkDirectory.FullName, true);
        }

        [Fact]
        public async Task CreateVideoManifestChunksFromManifestOfAnEarlierVersionThrowsAsync()
        {
            // Setup.
            //a v1 manifest can have no creation date, which a 3.0 one requires
            var manifest = VideoManifest.BuildManifestV1(
                aspectRatio: 1.78f,
                createdAt: DateTimeOffset.UnixEpoch,
                description: "My description",
                duration: TimeSpan.FromSeconds(42),
                title: "I'm a title",
                ownerEthAddress: "0x7cd4878e21d9ce3da6611ae27a1b73827af81374",
                personalData: null,
                videoSources: [new VideoManifestVideoSource("720p.mp4", VideoType.Mp4, "720p", 1234, [], [], [], SwarmReference.PlainZero)],
                thumbnail: new VideoManifestImage(
                    1.78f,
                    "UcGkx38v?CKhoej[j[jtM|bHs:jZjaj[j@ay",
                    [new VideoManifestImageSource("720.jpeg", ImageType.Jpeg, 720, SwarmReference.PlainZero)]));
            var videoManifestService = new VideoManifestService(new ChunkService());
            var chunkDirectory = Directory.CreateTempSubdirectory();

            // Action.
            var exception = await Assert.ThrowsAsync<VideoManifestValidationException>(
                () => videoManifestService.CreateVideoManifestChunksAsync(
                    manifest,
                    chunkDirectory.FullName,
                    cancellationToken: TestContext.Current.CancellationToken));

            // Assert.
            Assert.Equal([new ValidationError(ValidationErrorType.MissingManifestCreationTime)], exception.ValidationErrors);
            Assert.Empty(Directory.GetFileSystemEntries(chunkDirectory.FullName));

            // Cleanup.
            Directory.Delete(chunkDirectory.FullName, true);
        }

        [Fact]
        public async Task CreateVideoManifestChunksFromReadManifestThrowsAsync()
        {
            // Setup.
            var videoManifestService = new VideoManifestService(new ChunkService());
            var chunkDirectory = Directory.CreateTempSubdirectory();
            var manifestReference = await videoManifestService.CreateVideoManifestChunksAsync(
                VideoManifest.BuildManifestV3(
                    aspectRatio: 1.78f,
                    createdAt: new DateTimeOffset(2026, 01, 01, 0, 0, 0, TimeSpan.Zero),
                    description: "My description",
                    duration: TimeSpan.FromSeconds(42),
                    isNsfw: false,
                    title: "I'm a title",
                    ownerEthAddress: "0x7cd4878e21d9ce3da6611ae27a1b73827af81374",
                    personalData: null,
                    videoSources: [new VideoManifestVideoSource("720p.mp4", VideoType.Mp4, "720p", 1234, [], [], [], SwarmReference.PlainZero)],
                    thumbnail: new VideoManifestImage(
                        aspectRatio: 1.78f,
                        "UcGkx38v?CKhoej[j[jtM|bHs:jZjaj[j@ay",
                        [new VideoManifestImageSource("720.jpeg", ImageType.Jpeg, 720, SwarmReference.PlainZero)]),
                    captionSources: []),
                chunkDirectory.FullName,
                cancellationToken: TestContext.Current.CancellationToken);
            var readManifest = (await videoManifestService.GetPublishedVideoManifestAsync(
                manifestReference,
                new LocalDirectoryChunkStore(chunkDirectory.FullName),
                TestContext.Current.CancellationToken)).Manifest!;

            // Action.
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(
                () => videoManifestService.CreateVideoManifestChunksAsync(
                    readManifest,
                    chunkDirectory.FullName,
                    cancellationToken: TestContext.Current.CancellationToken));

            // Assert.
            Assert.Contains("sources/mp4/720p.mp4", exception.Message, StringComparison.Ordinal);

            // Cleanup.
            Directory.Delete(chunkDirectory.FullName, true);
        }
        
        [Theory, MemberData(nameof(ParseManifestTests))]
        public async Task ParseManifestAsync(ParseManifestTestElement test)
        {
            ArgumentNullException.ThrowIfNull(test);
            
            // Setup.
            var chunkStore = new MemoryChunkStore();
            var rootHash = await test.UploadContentsAsync(chunkStore);
            var logger = new RecordingLogger<VideoManifestService>();
            VideoManifestService videoManifestService = new(new ChunkService(), logger);
        
            // Action.
            var videoManifest = await videoManifestService.GetPublishedVideoManifestAsync(
                rootHash,
                chunkStore,
                TestContext.Current.CancellationToken);
        
            // Assert.
            Assert.Equal(test.ExpectedManifest, videoManifest);
            var logEvent = Assert.Single(logger.Events);
            Assert.Equal((LogLevel.Debug, "PublishedVideoManifestRead"), (logEvent.Level, logEvent.Name));
            Assert.Contains(rootHash.ToString(), logEvent.Message, StringComparison.Ordinal);
            Assert.Contains(
                $"{test.ExpectedManifest.ValidationErrors.Count} validation errors",
                logEvent.Message,
                StringComparison.Ordinal);
        }

        [Theory]
        [InlineData("3.0", ""","nsfw":true""", true)]
        [InlineData("3.0", ""","nsfw":false""", false)]
        [InlineData("3.0", "", false)]
        [InlineData("2.1", ""","nsfw":true""", false)]
        public async Task ParseManifestReadsTheNsfwMarkerAsync(
            string version,
            string nsfwJson,
            bool expectedIsNsfw)
        {
            // Setup.
            var chunkStore = new MemoryChunkStore();
            var manifest = BuildNewManifestHelper(chunkStore);
            AddRootFileToManifestHelper(manifest, "preview", await UploadStringFileHelper(
                $$"""{"v":"{{version}}","title":"I'm a title","createdAt":1724285934,"ownerAddress":"0x6163C4b8264a03CCAc412B83cbD1B551B6c6C246","duration":587,"thumbnail":{"aspectRatio":1.5,"blurhash":"blurhash","sources":[{"type":"png","width":720,"path":"thumb/720.png"}]}{{nsfwJson}}}""", chunkStore));
            AddFileToManifestHelper(manifest, "details", await UploadStringFileHelper(
                """{"description":"my description","aspectRatio":1.7777778,"sources":[{"type":"mp4","quality":"720p","path":"sources/mp4/720p.mp4","size":1234}]}""", chunkStore));
            var rootHash = (await manifest.GetReferenceAsync(new Hasher(), TestContext.Current.CancellationToken)).Hash;
            VideoManifestService videoManifestService = new(new ChunkService());

            // Action.
            var publishedManifest = await videoManifestService.GetPublishedVideoManifestAsync(
                rootHash,
                chunkStore,
                TestContext.Current.CancellationToken);

            // Assert.
            //the marker is a field of 3.0, and a missing one is false: a manifest of an earlier version is not marked,
            //whatever it carries
            Assert.Empty(publishedManifest.ValidationErrors);
            Assert.Equal(expectedIsNsfw, publishedManifest.Manifest!.IsNsfw);
        }

        [Fact]
        public async Task ParseManifestStopsWhenCanceledAsync()
        {
            // Setup.
            var videoManifestService = new VideoManifestService(new ChunkService());
            var chunkDirectory = Directory.CreateTempSubdirectory();
            try
            {
                var manifestReference = await videoManifestService.CreateVideoManifestChunksAsync(
                    BuildVideoManifestHelper(),
                    chunkDirectory.FullName,
                    cancellationToken: TestContext.Current.CancellationToken);

                // Action and assert.
                //a store reading the chunks from a directory, or from a node, stops a canceled read
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                    videoManifestService.GetPublishedVideoManifestAsync(
                        manifestReference,
                        new LocalDirectoryChunkStore(chunkDirectory.FullName),
                        new CancellationToken(true)));
            }
            finally
            {
                chunkDirectory.Delete(true);
            }
        }

        [Fact]
        public async Task ParseManifestThrowsWhenADocumentCantBeReadAsync()
        {
            // Setup.
            var chunkStore = new MemoryChunkStore();
            var manifest = BuildNewManifestHelper(chunkStore);
            var (preview, _) = BuildManifestDocumentsHelper(3);
            AddRootFileToManifestHelper(manifest, "preview", await UploadStringFileHelper(preview.ToJsonString(), chunkStore));
            AddFileToManifestHelper(manifest, "details", "e44671417466df08d3b67d74a081021ab2bba70224fc0d6e4d00c35d80328c6c"); //never uploaded
            var rootHash = (await manifest.GetReferenceAsync(new Hasher(), TestContext.Current.CancellationToken)).Hash;
            VideoManifestService videoManifestService = new(new ChunkService());

            // Action.
            //the content could be read later: it says nothing about the manifest
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                videoManifestService.GetPublishedVideoManifestAsync(
                    rootHash,
                    chunkStore,
                    TestContext.Current.CancellationToken));
        }

        [Fact]
        public async Task ParseManifestV1WithThumbnailAddressIsInvalidAsync()
        {
            // Setup.
            var chunkStore = new MemoryChunkStore();
            var manifest = BuildNewManifestHelper(chunkStore);
            AddRootFileToManifestHelper(manifest, "manifest", await UploadStringFileHelper(
                """{"v":"1.1","title":"title 3","description":"test!!!","duration":19,"originalQuality":"1954p","ownerAddress":"0x6163C4b8264a03CCAc412B83cbD1B551B6c6C246","createdAt":1660397733617,"updatedAt":1660397733617,"thumbnail":{"blurhash":"UTHoa;-VEVO=??v]SlOu2ep0slR:kisia*bJ","aspectRatio":1.7777777777777777,"sources":{"720w":"5d69d94f1ffa17560a88abc4a99aa40b0cabe6012766f51e5c19193887adacb1/720.jpg"}},"sources":[{"reference":"e44671417466df08d3b67d74a081021ab2bba70224fc0d6e4d00c35d80328c6c","quality":"1954p","size":3739997,"bitrate":1574736}],"batchId":"5d35cbf4cea6349c1f74340ce9f0befd7a60a17426508da7b205871d683a3a23"}""", chunkStore));
            var rootHash = (await manifest.GetReferenceAsync(new Hasher(), TestContext.Current.CancellationToken)).Hash;
            VideoManifestService videoManifestService = new(new ChunkService());

            // Action.
            var publishedManifest = await videoManifestService.GetPublishedVideoManifestAsync(
                rootHash,
                chunkStore,
                TestContext.Current.CancellationToken);

            // Assert.
            Assert.Null(publishedManifest.Manifest);
            Assert.Equal(
                [(ValidationErrorType.InvalidThumbnailSource, "Thumbnail has an invalid reference")],
                publishedManifest.ValidationErrors.Select(e => (e.ErrorType, e.ErrorMessage)));
        }

        [Theory]
        [InlineData("""{"path":"sources/mp4/720p/playlist.m3u8","quality":"720p","size":100}""", "[]", "Invalid video variant path")]
        [InlineData("""{"path":"sources/hls/720p/playlist.m3u8","quality":"720p","size":100}""", """[{"path":"audio/playlist.m3u8","size":10}]""", "Invalid audio stream path")]
        public async Task ParseManifestV3WithAPlaylistOutOfTheDirectoryOfItsSourceIsInvalidAsync(
            string variantJson,
            string audioJson,
            string expectedErrorMessage)
        {
            // Setup.
            var chunkStore = new MemoryChunkStore();
            var manifest = BuildNewManifestHelper(chunkStore);
            AddRootFileToManifestHelper(manifest, "preview", await UploadStringFileHelper(
                """{"v":"3.0","title":"I'm a title","createdAt":1724285934,"ownerAddress":"0x6163C4b8264a03CCAc412B83cbD1B551B6c6C246","duration":587}""", chunkStore));
            AddFileToManifestHelper(manifest, "details", await UploadStringFileHelper(
                $$"""{"description":"my description","aspectRatio":1.7777778,"sources":[{"type":"hls","path":"sources/hls/master.m3u8","size":7425,"variants":[{{variantJson}}],"audio":{{audioJson}}}]}""", chunkStore));
            var rootHash = (await manifest.GetReferenceAsync(new Hasher(), TestContext.Current.CancellationToken)).Hash;
            VideoManifestService videoManifestService = new(new ChunkService());

            // Action.
            var publishedManifest = await videoManifestService.GetPublishedVideoManifestAsync(
                rootHash,
                chunkStore,
                TestContext.Current.CancellationToken);

            // Assert.
            //the variants and the audio streams of an Hls source are in its directory, as the source
            Assert.Null(publishedManifest.Manifest);
            Assert.Equal(
                [(ValidationErrorType.InvalidVideoSource, expectedErrorMessage)],
                publishedManifest.ValidationErrors.Select(e => (e.ErrorType, e.ErrorMessage)));
        }

        [Theory, MemberData(nameof(ValidateManifestTests))]
        public async Task ParseManifestValidatesItWithTheRulesOfItsVersionAsync(ValidateManifestTestElement test)
        {
            ArgumentNullException.ThrowIfNull(test);

            // Setup.
            var (preview, details) = BuildManifestDocumentsHelper(test.MajorVersion);
            test.AlterDocuments(preview, details);

            var chunkStore = new MemoryChunkStore();
            var manifest = BuildNewManifestHelper(chunkStore);
            AddRootFileToManifestHelper(manifest, "preview", await UploadStringFileHelper(preview.ToJsonString(), chunkStore));
            if (details != preview)
                AddFileToManifestHelper(manifest, "details", await UploadStringFileHelper(details.ToJsonString(), chunkStore));
            var rootHash = (await manifest.GetReferenceAsync(new Hasher(), TestContext.Current.CancellationToken)).Hash;
            VideoManifestService videoManifestService = new(new ChunkService());

            // Action.
            var publishedManifest = await videoManifestService.GetPublishedVideoManifestAsync(
                rootHash,
                chunkStore,
                TestContext.Current.CancellationToken);

            // Assert.
            Assert.Equal(test.ExpectedErrors, publishedManifest.ValidationErrors);
            Assert.Equal(test.ExpectedErrors.Any(), publishedManifest.Manifest is null);
        }

        [Theory]
        [InlineData("not json", null, "The manifest is not a json object")]
        [InlineData("[]", null, "The manifest is not a json object")]
        [InlineData("""{"v":"\ud800"}""", null, "Invalid manifest version: ")]
        [InlineData("""{"v":"2.1"}""", "not json", "The details manifest is not a json object")]
        [InlineData("""{"v":"2.1"}""", "[]", "The details manifest is not a json object")]
        [InlineData("""{"v":"3.0"}""", "not json", "The details manifest is not a json object")]
        [InlineData("""{"v":"3.0"}""", "[]", "The details manifest is not a json object")]
        public async Task ParseManifestWithAMalformedDocumentIsInvalidAsync(
            string preview,
            string? details,
            string expectedErrorMessage)
        {
            // Setup.
            var chunkStore = new MemoryChunkStore();
            var manifest = BuildNewManifestHelper(chunkStore);
            AddRootFileToManifestHelper(manifest, "preview", await UploadStringFileHelper(preview, chunkStore));
            if (details is not null)
                AddFileToManifestHelper(manifest, "details", await UploadStringFileHelper(details, chunkStore));
            var rootHash = (await manifest.GetReferenceAsync(new Hasher(), TestContext.Current.CancellationToken)).Hash;
            VideoManifestService videoManifestService = new(new ChunkService());

            // Action.
            var publishedManifest = await videoManifestService.GetPublishedVideoManifestAsync(
                rootHash,
                chunkStore,
                TestContext.Current.CancellationToken);

            // Assert.
            Assert.Null(publishedManifest.Manifest);
            Assert.Equal(
                [(ValidationErrorType.JsonConvert, expectedErrorMessage)],
                publishedManifest.ValidationErrors.Select(e => (e.ErrorType, e.ErrorMessage)));
        }

        [Theory, MemberData(nameof(ParseManifestTests))]
        public async Task ParseManifestWithFileProviderAsync(ParseManifestTestElement test)
        {
            ArgumentNullException.ThrowIfNull(test);
            
            // Setup.
            var chunkStore = new MemoryChunkStore();
            var rootHash = await test.UploadContentsAsync(chunkStore);
            var swarmClientMock = BuildSwarmClientMockHelper(chunkStore);
            var uFileProvider = new UFileProvider(new Mock<IHttpClientFactory>().Object)
                .UseSwarmUFiles(swarmClientMock.Object);
            VideoManifestService videoManifestService = new(new ChunkService());
        
            // Action.
            var videoManifest = await videoManifestService.GetPublishedVideoManifestAsync(
                rootHash,
                uFileProvider,
                TestContext.Current.CancellationToken);
        
            // Assert.
            Assert.Equal(test.ExpectedManifest, videoManifest);
            //only the files of the manifest are read: the preview, and the details since v2
            SwarmAddress[] expectedReadAddresses = test.ExpectedManifest.SchemaVersion!.Major >= 2 ?
                [new SwarmAddress(rootHash), new SwarmAddress(rootHash, "details")] :
                [new SwarmAddress(rootHash)];
            Assert.Equal(expectedReadAddresses, GetReadAddressesHelper(swarmClientMock));
        }
        
        // Helpers.
        private static void AddFileToManifestHelper(
            WritableMantarayManifest manifest,
            string path,
            SwarmReference fileReference) =>
            manifest.Add(path, ManifestEntry.NewFile(fileReference, new Dictionary<string, string>()));
        
        private static void AddRootFileToManifestHelper(
            WritableMantarayManifest manifest,
            string rootFileName,
            SwarmReference rootFileReference)
        {
            manifest.Add(
                MantarayManifestBase.RootPath,
                ManifestEntry.NewDirectory(
                    new Dictionary<string, string>
                    {
                        [ManifestEntry.WebsiteIndexDocPathKey] = rootFileName,
                    }));

            AddFileToManifestHelper(manifest, rootFileName, rootFileReference);
        }

        /// <summary>
        /// Make the documents of a valid manifest of a video the ones of a content of audio alone
        /// </summary>
        private static void AlterManifestDocumentsToAudioOnlyHelper(JsonObject preview, JsonObject details)
        {
            preview["audioOnly"] = true;
            details.Remove("aspectRatio");
            details["sources"] = JsonNode.Parse(
                """[{"type":"hls","path":"sources/hls/master.m3u8","size":1234,"variants":[],"audio":[{"path":"sources/hls/audio/playlist.m3u8","codecs":"mp4a.40.2","size":1000}]}]""");
        }

        /// <summary>
        /// Build the preview and the details of a valid manifest, the same document for a v1 one
        /// </summary>
        private static (JsonObject Preview, JsonObject Details) BuildManifestDocumentsHelper(int majorVersion)
        {
            if (majorVersion == 1)
            {
                var document = JsonNode.Parse(
                    $$"""
                    {
                        "v":"1.2","title":"Title","description":"Description","originalQuality":"720p","duration":42,"createdAt":1720111542000,
                        "ownerAddress":"0x6163C4b8264a03CCAc412B83cbD1B551B6c6C246",
                        "sources":[{"quality":"720p","reference":"{{SwarmReference.PlainZero}}","size":1234}]
                    }
                    """)!.AsObject();
                return (document, document);
            }

            return (
                JsonNode.Parse(
                    $$"""
                    {
                        "v":"{{majorVersion}}.0","title":"Title","duration":42,"createdAt":1720111542,
                        "ownerAddress":"0x6163C4b8264a03CCAc412B83cbD1B551B6c6C246",
                        "thumbnail":{"aspectRatio":1.5,"blurhash":"blurhash","sources":[{"type":"png","width":720,"path":"thumb/720.png"}]}
                    }
                    """)!.AsObject(),
                JsonNode.Parse(
                    """
                    {
                        "description":"Description","aspectRatio":1.5,
                        "captions":[{"label":"English","lang":"en","path":"captions/en.vtt"}],
                        "sources":[{"type":"mp4","quality":"720p","path":"sources/mp4/720p.mp4","size":1234}]
                    }
                    """)!.AsObject());
        }

        private static WritableMantarayManifest BuildNewManifestHelper(IChunkStore chunkStore)
        {
            var manifest = new WritableMantarayManifest(
                chunkStore,
                new FakePostageStamper(),
                RedundancyLevel.None,
                false,
                0,
                null);
            return manifest;
        }

        private static Mock<ISwarmClient> BuildSwarmClientMockHelper(IReadOnlyChunkStore chunkStore)
        {
            var swarmClientMock = new Mock<ISwarmClient>();
            swarmClientMock.Setup(c => c.GetFileAsync(
                    It.IsAny<SwarmAddress>(),
                    It.IsAny<bool?>(),
                    It.IsAny<RedundancyLevel?>(),
                    It.IsAny<RedundancyStrategy?>(),
                    It.IsAny<bool?>(),
                    It.IsAny<string?>(),
                    It.IsAny<int?>(),
                    It.IsAny<long?>(),
                    It.IsAny<string?>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()))
                .Returns(new InvocationFunc(invocation =>
                    GetFileResponseHelper((SwarmAddress)invocation.Arguments[0]!, chunkStore)));
            return swarmClientMock;
        }

        private static VideoManifest BuildVideoManifestHelper() =>
            VideoManifest.BuildManifestV3(
                aspectRatio: 0.123f,
                createdAt: new DateTimeOffset(2024, 07, 04, 16, 45, 42, TimeSpan.Zero),
                description: "My description",
                duration: TimeSpan.FromSeconds(42),
                isNsfw: false,
                title: "I'm a title",
                ownerEthAddress: "0x7cd4878e21d9ce3da6611ae27a1b73827af81374",
                personalData: "my personal data",
                videoSources:
                [
                    new VideoManifestVideoSource(
                        sourceRelativePath: "master.m3u8",
                        videoType: VideoType.Hls,
                        quality: null,
                        totalSourceSize: 45678,
                        variants: [new("720p/playlist.m3u8", "720p", "avc1.64001f,mp4a.40.2", 45000)],
                        audioStreams: [],
                        additionalFiles:
                        [
                            new("720p/playlist.m3u8", SwarmReference.PlainZero, true),
                            new("720p/1.ts", SwarmReference.PlainZero, false),
                            new("720p/2.ts", SwarmReference.PlainZero, false)
                        ],
                        directContentReference: SwarmReference.PlainZero)
                ],
                thumbnail: new VideoManifestImage(
                    aspectRatio: 0.123f,
                    "UcGkx38v?CKhoej[j[jtM|bHs:jZjaj[j@ay",
                    [
                        new VideoManifestImageSource(
                            fileName: "720.png",
                            imageType: ImageType.Png,
                            width: 720,
                            directContentReference: SwarmReference.PlainZero)
                    ]),
                captionSources:
                [
                    new VideoManifestCaptionSource(
                        "eng",
                        "en-uk",
                        "0.ts",
                        SwarmReference.PlainZero)
                ],
                updatedAt: new DateTimeOffset(2024, 07, 12, 12, 01, 08, TimeSpan.Zero));

        private static async Task<FileResponse> GetFileResponseHelper(
            SwarmAddress address,
            IReadOnlyChunkStore chunkStore) =>
            new(new SwarmResponseHeaders(new Dictionary<string, IEnumerable<string>>()),
                await new ChunkService().GetFileStreamFromAddressAsync(
                    address,
                    ManifestPathResolver.BrowserResolver,
                    chunkStore));
        
        private static SwarmAddress[] GetReadAddressesHelper(Mock<ISwarmClient> swarmClientMock) =>
            swarmClientMock.Invocations
                .Where(i => i.Method.Name == nameof(ISwarmClient.GetFileAsync))
                .Select(i => (SwarmAddress)i.Arguments[0]!)
                .ToArray();

        private static async Task<SwarmReference> UploadStringFileHelper(
            string strValue,
            IChunkStore chunkStore)
        {
            using var fileHasherPipeline = HasherPipelineBuilder.BuildNewHasherPipeline(
                chunkStore,
                new FakePostageStamper(),
                RedundancyLevel.None,
                false,
                0,
                null);
            await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(strValue));
            return await fileHasherPipeline.HashDataAsync(stream).ConfigureAwait(false);
        }
    }
}