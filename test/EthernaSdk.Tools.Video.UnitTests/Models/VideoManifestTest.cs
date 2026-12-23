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

using Etherna.SwarmSdk.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace Etherna.Sdk.Tools.Video.Models
{
    public class VideoManifestTest
    {
        // Classes.
        public class RefusedManifestTestElement(
            Func<VideoManifest> buildManifest,
            params ValidationError[] expectedErrors)
        {
            public Func<VideoManifest> BuildManifest { get; } = buildManifest;
            public IEnumerable<ValidationError> ExpectedErrors { get; } = expectedErrors;
        }

        public class SerializeManifestTestElement(
            VideoManifest manifest,
            string expectedPreviewResult,
            string expectedDetailResult)
        {
            public VideoManifest Manifest { get; } = manifest;
            public string ExpectedDetailResult { get; } = expectedDetailResult;
            public string ExpectedPreviewResult { get; } = expectedPreviewResult;
        }
        
        // Data.
        public static IEnumerable<object[]> RefusedManifestTests
        {
            get
            {
                var hlsSource = new VideoManifestVideoSource(
                    "master.m3u8",
                    VideoType.Hls,
                    null,
                    1234,
                    [new("720p/playlist.m3u8", "720p", null, 1234)],
                    [],
                    [],
                    SwarmReference.PlainZero);
                var audioOnlySource = new VideoManifestVideoSource(
                    "master.m3u8",
                    VideoType.Hls,
                    null,
                    1234,
                    [],
                    [new("audio/playlist.m3u8", "mp4a.40.2", 1234)],
                    [],
                    SwarmReference.PlainZero);
                var tests = new List<RefusedManifestTestElement>
                {
                    //texts
                    new(() => BuildManifestWithValues(title: ""),
                        new ValidationError(ValidationErrorType.MissingTitle)),
                    new(() => BuildManifestWithValues(title: new string('t', VideoManifest.TitleMaxLength + 1)),
                        new ValidationError(ValidationErrorType.InvalidTitle, "Title is too long: 201 characters, the limit is 200")),
                    new(() => BuildManifestWithValues(description: null!),
                        new ValidationError(ValidationErrorType.MissingDescription)),
                    new(() => BuildManifestWithValues(description: new string('d', VideoManifest.DescriptionMaxLength + 1)),
                        new ValidationError(ValidationErrorType.InvalidDescription, "Description is too long: 5001 characters, the limit is 5000")),
                    new(() => BuildManifestWithValues(personalData: new string('p', VideoManifest.PersonalDataMaxLength + 1)),
                        new ValidationError(ValidationErrorType.InvalidPersonalData, "Personal data is too long: 201 characters, the limit is 200")),

                    //other values. The duration and the creation date are declared in seconds. The aspect ratio is
                    //the one of the video, which a content of audio alone doesn't have
                    new(() => BuildManifestWithValues(aspectRatio: 0),
                        new ValidationError(ValidationErrorType.InvalidAspectRatio)),
                    new(() => BuildManifestWithValues(aspectRatio: null),
                        new ValidationError(ValidationErrorType.InvalidAspectRatio)),
                    new(() => BuildManifestWithValues(aspectRatio: 1.5f, videoSources: [audioOnlySource]),
                        new ValidationError(ValidationErrorType.InvalidAspectRatio)),
                    new(() => BuildManifestWithValues(createdAt: DateTimeOffset.UnixEpoch.AddMilliseconds(999)),
                        new ValidationError(ValidationErrorType.MissingManifestCreationTime)),
                    new(() => BuildManifestWithValues(duration: TimeSpan.FromMilliseconds(999)),
                        new ValidationError(ValidationErrorType.MissingDuration)),

                    //entries
                    new(() => BuildManifestWithValues(videoSources: []),
                        new ValidationError(ValidationErrorType.InvalidVideoSource, "Missing sources")),
                    new(() => BuildManifestWithValues(videoSources: [hlsSource, hlsSource]),
                        new ValidationError(ValidationErrorType.InvalidVideoSource, "More than one Hls video source")),
                    new(() => BuildManifestWithValues(videoSources: [new VideoManifestVideoSource("master.m3u8", VideoType.Hls, null, 1234, [], [], [], SwarmReference.PlainZero)]),
                        new ValidationError(ValidationErrorType.InvalidVideoSource, "Hls video source has neither variants nor audio streams")),
                    new(() => BuildManifestWithValues(hasThumbnail: false),
                        new ValidationError(ValidationErrorType.MissingThumbnail)),
                    new(() => BuildManifestWithValues(thumbnail: new VideoManifestImage(1.5f, "blurhash", [])),
                        new ValidationError(ValidationErrorType.InvalidThumbnailSource, "Thumbnail has missing sources")),

                    //every value that breaks a rule is reported, not only the first one
                    new(() => BuildManifestWithValues(
                            description: new string('d', 6000),
                            personalData: new string('p', 250),
                            title: new string('t', 300)),
                        new ValidationError(ValidationErrorType.InvalidTitle, "Title is too long: 300 characters, the limit is 200"),
                        new ValidationError(ValidationErrorType.InvalidDescription, "Description is too long: 6000 characters, the limit is 5000"),
                        new ValidationError(ValidationErrorType.InvalidPersonalData, "Personal data is too long: 250 characters, the limit is 200"))
                };

                return tests.Select(t => new object[] { t });
            }
        }

        public static IEnumerable<object[]> SerializeManifestTests
        {
            get
            {
                var tests = new List<SerializeManifestTestElement>
                {
                    new(VideoManifest.BuildManifestV3(
                            aspectRatio: 0.123f,
                            createdAt: new DateTimeOffset(2024, 07, 04, 16, 45, 42, TimeSpan.Zero),
                            description: "My description",
                            duration: TimeSpan.FromSeconds(42),
                            isNsfw: true,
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
                                    variants:
                                    [
                                        new("720p/playlist.m3u8", "720p", "av01.0.05M.08,mp4a.40.2", 30000),
                                        new("360p/playlist.m3u8", "360p", null, 12000)
                                    ],
                                    audioStreams: [new("audio/playlist.m3u8", null, 3000)],
                                    additionalFiles:
                                    [
                                        new("720p/playlist.m3u8", SwarmReference.PlainZero, true),
                                        new("720p/1.ts", SwarmReference.PlainZero, false),
                                        new("360p/playlist.m3u8", SwarmReference.PlainZero, true),
                                        new("360p/1.ts", SwarmReference.PlainZero, false),
                                        new("audio/playlist.m3u8", SwarmReference.PlainZero, true),
                                        new("audio/1.m4s", SwarmReference.PlainZero, false)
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
                            updatedAt: new DateTimeOffset(2024, 07, 12, 12, 01, 08, TimeSpan.Zero)),
                        //the preview of a video marked as not safe for work carries the marker
                        """{"v":"3.0","title":"I\u0027m a title","createdAt":1720111542,"updatedAt":1720785668,"ownerAddress":"0x7cd4878E21D9Ce3da6611Ae27A1b73827AF81374","duration":42,"thumbnail":{"aspectRatio":0.123,"blurhash":"UcGkx38v?CKhoej[j[jtM|bHs:jZjaj[j@ay","sources":[{"width":720,"type":"png","path":"thumb/720.png"}]},"nsfw":true}""",
                        //the Hls source lists its variants, with their codecs when it knows them, and its audio streams
                        """{"description":"My description","aspectRatio":0.123,"personalData":"my personal data","sources":[{"type":"hls","path":"sources/hls/master.m3u8","size":45678,"variants":[{"path":"sources/hls/720p/playlist.m3u8","quality":"720p","codecs":"av01.0.05M.08,mp4a.40.2","size":30000},{"path":"sources/hls/360p/playlist.m3u8","quality":"360p","size":12000}],"audio":[{"path":"sources/hls/audio/playlist.m3u8","size":3000}]}],"captions":[{"label":"eng","lang":"en-uk","path":"captions/0.ts"}]}"""),
                    new(VideoManifest.BuildManifestV3(
                            aspectRatio: 1.7777778f,
                            createdAt: new DateTimeOffset(2024, 07, 04, 16, 45, 42, TimeSpan.Zero),
                            description: "My description",
                            duration: TimeSpan.FromSeconds(42),
                            isNsfw: false,
                            title: "I'm a title",
                            ownerEthAddress: "0x7cd4878e21d9ce3da6611ae27a1b73827af81374",
                            personalData: null,
                            videoSources:
                            [
                                new VideoManifestVideoSource(
                                    sourceRelativePath: "720p.mp4",
                                    videoType: VideoType.Mp4,
                                    quality: "720p",
                                    totalSourceSize: 1234,
                                    variants: [],
                                    audioStreams: [],
                                    additionalFiles: [],
                                    directContentReference: SwarmReference.PlainZero)
                            ],
                            thumbnail: new VideoManifestImage(
                                aspectRatio: 1.7777778f,
                                "UcGkx38v?CKhoej[j[jtM|bHs:jZjaj[j@ay",
                                [
                                    new VideoManifestImageSource(
                                        fileName: "720.png",
                                        imageType: ImageType.Png,
                                        width: 720,
                                        directContentReference: SwarmReference.PlainZero)
                                ]),
                            captionSources: []),
                        //the preview of a video not marked leaves the marker out
                        """{"v":"3.0","title":"I\u0027m a title","createdAt":1720111542,"ownerAddress":"0x7cd4878E21D9Ce3da6611Ae27A1b73827AF81374","duration":42,"thumbnail":{"aspectRatio":1.7777778,"blurhash":"UcGkx38v?CKhoej[j[jtM|bHs:jZjaj[j@ay","sources":[{"width":720,"type":"png","path":"thumb/720.png"}]}}""",
                        //an Mp4 source has no variants and no audio streams
                        """{"description":"My description","aspectRatio":1.7777778,"sources":[{"type":"mp4","quality":"720p","path":"sources/mp4/720p.mp4","size":1234}],"captions":[]}"""),
                    new(VideoManifest.BuildManifestV3(
                            aspectRatio: null,
                            createdAt: new DateTimeOffset(2024, 07, 04, 16, 45, 42, TimeSpan.Zero),
                            description: "My description",
                            duration: TimeSpan.FromSeconds(42),
                            isNsfw: false,
                            title: "I'm a title",
                            ownerEthAddress: "0x7cd4878e21d9ce3da6611ae27a1b73827af81374",
                            personalData: null,
                            videoSources:
                            [
                                new VideoManifestVideoSource(
                                    sourceRelativePath: "master.m3u8",
                                    videoType: VideoType.Hls,
                                    quality: null,
                                    totalSourceSize: 9500,
                                    variants: [],
                                    audioStreams:
                                    [
                                        new("aac/playlist.m3u8", "mp4a.40.2", 3000),
                                        new("flac/playlist.m3u8", "flac", 6000),
                                        new("it/playlist.m3u8", null, 500)
                                    ],
                                    additionalFiles: [],
                                    directContentReference: SwarmReference.PlainZero)
                            ],
                            thumbnail: new VideoManifestImage(
                                aspectRatio: 1,
                                "UcGkx38v?CKhoej[j[jtM|bHs:jZjaj[j@ay",
                                [
                                    new VideoManifestImageSource(
                                        fileName: "720.png",
                                        imageType: ImageType.Png,
                                        width: 720,
                                        directContentReference: SwarmReference.PlainZero)
                                ]),
                            captionSources: []),
                        //the preview of a content of audio alone tells it
                        """{"v":"3.0","title":"I\u0027m a title","createdAt":1720111542,"ownerAddress":"0x7cd4878E21D9Ce3da6611Ae27A1b73827AF81374","duration":42,"thumbnail":{"aspectRatio":1,"blurhash":"UcGkx38v?CKhoej[j[jtM|bHs:jZjaj[j@ay","sources":[{"width":720,"type":"png","path":"thumb/720.png"}]},"audioOnly":true}""",
                        //its details have no aspect ratio, and its Hls source lists no variants: its audio streams, each
                        //with its codecs when the master playlist declares them
                        """{"description":"My description","sources":[{"type":"hls","path":"sources/hls/master.m3u8","size":9500,"variants":[],"audio":[{"path":"sources/hls/aac/playlist.m3u8","codecs":"mp4a.40.2","size":3000},{"path":"sources/hls/flac/playlist.m3u8","codecs":"flac","size":6000},{"path":"sources/hls/it/playlist.m3u8","size":500}]}],"captions":[]}""")
                };

                return tests.Select(t => new object[] { t });
            }
        }
        
        // Tests.
        [Theory]
        [InlineData(true, false, false, true)] //an Hls source with audio streams and no variants
        [InlineData(true, true, false, false)] //its variants are a video
        [InlineData(false, false, true, false)] //an Mp4 source is a video
        [InlineData(true, false, true, false)] //a source with a video is enough
        public void BuildManifestV3_GivesAContentOfAudioAloneWhenNoSourceHasAVideo(
            bool hasHlsSource,
            bool hasVariants,
            bool hasMp4Source,
            bool expectedIsAudioOnly)
        {
            // Setup.
            List<VideoManifestVideoSource> videoSources = [];
            if (hasHlsSource)
                videoSources.Add(new VideoManifestVideoSource(
                    "master.m3u8",
                    VideoType.Hls,
                    null,
                    1234,
                    hasVariants ? [new("720p/playlist.m3u8", "720p", null, 1000)] : [],
                    [new("audio/playlist.m3u8", "mp4a.40.2", 234)],
                    [],
                    SwarmReference.PlainZero));
            if (hasMp4Source)
                videoSources.Add(new VideoManifestVideoSource("720p.mp4", VideoType.Mp4, "720p", 1234, [], [], [], SwarmReference.PlainZero));

            // Action.
            var manifest = BuildManifestWithValues(
                aspectRatio: expectedIsAudioOnly ? null : 1.5f,
                videoSources: videoSources.ToArray());

            // Assert.
            Assert.Equal(expectedIsAudioOnly, manifest.IsAudioOnly);
        }

        [Theory, MemberData(nameof(RefusedManifestTests))]
        public void BuildManifestV3_RefusesTheValuesItsReadersRefuse(RefusedManifestTestElement test)
        {
            ArgumentNullException.ThrowIfNull(test);

            // Action.
            var exception = Assert.Throws<VideoManifestValidationException>(test.BuildManifest);

            // Assert.
            Assert.Equal(test.ExpectedErrors, exception.ValidationErrors);
            Assert.All(test.ExpectedErrors, e => Assert.Contains(e.ErrorMessage, exception.Message, StringComparison.Ordinal));
        }

        [Fact]
        public void EqualInstancesHaveEqualHashCodes()
        {
            // Setup.
            var manifest = BuildManifest();
            var other = BuildManifest();

            // Assert.
            Assert.Equal(manifest, other);
            Assert.Equal(manifest.GetHashCode(), other.GetHashCode());
        }

        [Fact]
        public void ManifestsDifferingOnlyInTheNsfwMarkerAreNotEqual()
        {
            // Setup.
            var manifest = BuildManifest(isNsfw: false);
            var markedManifest = BuildManifest(isNsfw: true);

            // Assert.
            //a manifest whose marker alone changed is another manifest, to publish again
            Assert.NotEqual(manifest, markedManifest);
        }

        [Theory, MemberData(nameof(SerializeManifestTests))]
        public void SerializeManifest(SerializeManifestTestElement test)
        {
            var previewResult = test.Manifest.SerializePreviewManifest();
            var detailResult = test.Manifest.SerializeDetailsManifest();
            
            Assert.Equal(test.ExpectedPreviewResult, previewResult);
            Assert.Equal(test.ExpectedDetailResult, detailResult);
        }

        // Helpers.
        private static VideoManifest BuildManifest(bool isNsfw = false) =>
            VideoManifest.BuildManifestV3(
                aspectRatio: 1.5f,
                createdAt: new DateTimeOffset(2024, 07, 04, 16, 45, 42, TimeSpan.Zero),
                description: "My description",
                duration: TimeSpan.FromSeconds(42),
                isNsfw: isNsfw,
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
                        variants: [new("720p/playlist.m3u8", "720p", "av01.0.05M.08,mp4a.40.2", 40000)],
                        audioStreams: [new("audio/playlist.m3u8", null, 5000)],
                        additionalFiles: [new("720p/0.ts", SwarmReference.PlainZero, false)],
                        directContentReference: SwarmReference.PlainZero)
                ],
                thumbnail: new VideoManifestImage(
                    aspectRatio: 1.5f,
                    blurhash: "UcGkx38v?CKhoej[j[jtM|bHs:jZjaj[j@ay",
                    sources: [new VideoManifestImageSource("720.png", ImageType.Png, 720, SwarmReference.PlainZero)]),
                captionSources: [new VideoManifestCaptionSource("English", "en", "en.vtt", SwarmReference.PlainZero)],
                updatedAt: new DateTimeOffset(2024, 07, 12, 12, 01, 08, TimeSpan.Zero));

        /// <summary>
        /// Build a valid manifest of an Mp4 video, but for the given values
        /// </summary>
        private static VideoManifest BuildManifestWithValues(
            float? aspectRatio = 1.5f,
            DateTimeOffset? createdAt = null,
            string description = "My description",
            TimeSpan? duration = null,
            bool hasThumbnail = true,
            string? personalData = null,
            VideoManifestImage? thumbnail = null,
            string title = "I'm a title",
            VideoManifestVideoSource[]? videoSources = null) =>
            VideoManifest.BuildManifestV3(
                aspectRatio: aspectRatio,
                createdAt: createdAt ?? new DateTimeOffset(2024, 07, 04, 16, 45, 42, TimeSpan.Zero),
                description: description,
                duration: duration ?? TimeSpan.FromSeconds(42),
                isNsfw: false,
                title: title,
                ownerEthAddress: "0x7cd4878e21d9ce3da6611ae27a1b73827af81374",
                personalData: personalData,
                videoSources: videoSources ??
                    [new VideoManifestVideoSource("720p.mp4", VideoType.Mp4, "720p", 1234, [], [], [], SwarmReference.PlainZero)],
                thumbnail: hasThumbnail ?
                    thumbnail ?? new VideoManifestImage(
                        1.5f,
                        "blurhash",
                        [new VideoManifestImageSource("720.png", ImageType.Png, 720, SwarmReference.PlainZero)]) :
                    null!,
                captionSources: []);
    }
}