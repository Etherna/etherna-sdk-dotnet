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
using Moq;
using System;
using System.Linq;
using System.Net.Http;
using Xunit;

namespace Etherna.Sdk.Tools.Video.Models
{
    public class HlsVideoEncodingTest
    {
        // Tests.
        [Fact]
        public void RefusesAVariantWithAnAudioRenditionThatIsNotOfTheEncoding()
        {
            // Setup.
            var audioRendition = BuildRenditionHelper("audio", HlsRenditionType.Audio);
            var variant = new HlsVideoVariant(
                BuildFileHelper("720p.m3u8"),
                [BuildFileHelper("720p.ts")],
                720,
                1280,
                null,
                audioRendition);

            HlsVideoEncoding BuildEncodingHelper(HlsRendition[] renditions) =>
                new(TimeSpan.FromSeconds(12), null, BuildFileHelper("master.m3u8"), [variant], [], renditions, []);

            // Assert.
            Assert.Same(audioRendition, Assert.Single(BuildEncodingHelper([audioRendition]).Renditions));
            Assert.Throws<ArgumentException>(() => BuildEncodingHelper([]));
        }

        [Fact]
        public void HasEachFileOfItsStreamsOnce()
        {
            // Setup.
            //two variants of the same playlist, a variant with the audio alone that is the audio rendition, and an
            //i-frame playlist that lists the segment of the variants
            var audioRendition = BuildRenditionHelper("audio", HlsRenditionType.Audio);
            var subtitlesRendition = BuildRenditionHelper("subtitles", HlsRenditionType.Subtitles);
            var playlistFile = BuildFileHelper("720p.m3u8", 20);
            var segmentFile = BuildFileHelper("720p.ts", 1000);
            var masterFile = BuildFileHelper("master.m3u8", 30);

            // Action.
            var encoding = new HlsVideoEncoding(
                TimeSpan.FromSeconds(12),
                null,
                masterFile,
                [
                    new HlsVideoVariant(playlistFile, [segmentFile], 720, 1280, "avc1.64001f,mp4a.40.2", audioRendition),
                    new HlsVideoVariant(playlistFile, [segmentFile], 720, 1280, "avc1.64001f", null)
                ],
                [new HlsAudioVariant(audioRendition.PlaylistFile, [.. audioRendition.MediaFiles], "mp4a.40.2")],
                [audioRendition, subtitlesRendition],
                [new HlsIFramePlaylist(BuildFileHelper("720p-iframes.m3u8", 5), [segmentFile])]);

            // Assert.
            Assert.Equal(
                ["720p.m3u8", "audio.m3u8", "subtitles.m3u8", "720p-iframes.m3u8"],
                encoding.PlaylistFiles.Select(f => f.FileName));
            Assert.Equal(["720p.ts", "audio.ts", "subtitles.ts"], encoding.MediaFiles.Select(f => f.FileName));
            Assert.Equal(30 + (20 + 10 + 10 + 5) + (1000 + 10 + 10), encoding.TotalByteSize);

            //each stream has its own size, with the files that another one lists too
            Assert.Equal([1020L, 1020L], encoding.Variants.Select(v => v.TotalByteSize));
            Assert.Equal(1005, Assert.Single(encoding.IFramePlaylists).TotalByteSize);

            //it is the encoding of a video, whose best variant is one of its video variants
            Assert.False(encoding.IsAudioOnly);
            Assert.NotNull(encoding.BestVariant);
        }

        [Fact]
        public void HasTheAudioAloneWithoutVideoVariants()
        {
            // Setup.
            //the audio of a content in two encodings, the first of which is the audio rendition of the master playlist
            //too
            var audioRendition = BuildRenditionHelper("aac", HlsRenditionType.Audio);
            HlsAudioVariant[] audioVariants =
            [
                new(audioRendition.PlaylistFile, [.. audioRendition.MediaFiles], "mp4a.40.2"),
                new(BuildFileHelper("flac.m3u8", 20), [BuildFileHelper("flac.m4s", 1000)], "flac")
            ];

            // Action.
            var encoding = new HlsVideoEncoding(
                TimeSpan.FromSeconds(12),
                null,
                BuildFileHelper("master.m3u8", 30),
                [],
                audioVariants,
                [audioRendition],
                []);

            // Assert.
            Assert.True(encoding.IsAudioOnly);
            Assert.Null(encoding.BestVariant);
            Assert.Equal(["aac.m3u8", "flac.m3u8"], encoding.PlaylistFiles.Select(f => f.FileName));
            Assert.Equal(["aac.ts", "flac.m4s"], encoding.MediaFiles.Select(f => f.FileName));
            Assert.Equal(30 + (10 + 20) + (10 + 1000), encoding.TotalByteSize);
        }

        [Fact]
        public void RefusesNeitherVideoNorAudioVariants()
        {
            // Setup.
            //an audio rendition is an alternative to the audio of a stream: with no stream, the encoding plays nothing
            var audioRendition = BuildRenditionHelper("audio", HlsRenditionType.Audio);

            // Assert.
            Assert.Throws<ArgumentException>(() => new HlsVideoEncoding(
                TimeSpan.FromSeconds(12),
                null,
                BuildFileHelper("master.m3u8"),
                [],
                [],
                [audioRendition],
                []));
        }

        // Helpers.
        private static FileBase BuildFileHelper(string fileName, long byteSize = 10) =>
            new(
                byteSize,
                fileName,
                new UFileProvider(new Mock<IHttpClientFactory>().Object).BuildNewUFile(new BasicUUri(fileName)),
                null);

        private static HlsRendition BuildRenditionHelper(string name, HlsRenditionType type) =>
            new(BuildFileHelper($"{name}.m3u8"), [BuildFileHelper($"{name}.ts")], type, name, null);
    }
}
