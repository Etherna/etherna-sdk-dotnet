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
using Xunit;

namespace Etherna.Sdk.Tools.Video.Models
{
    public class VideoManifestVideoSourceTest
    {
        // Tests.
        [Fact]
        public void EqualInstancesHaveEqualHashCodes()
        {
            // Setup.
            var videoSource = BuildVideoSource();
            var other = BuildVideoSource();

            // Assert.
            Assert.Equal(videoSource, other);
            Assert.Equal(videoSource.GetHashCode(), other.GetHashCode());
        }

        [Theory]
        [InlineData("avc1.64001f,mp4a.40.2", 40000, "mp4a.40.2", 5000)] //other codecs of a variant
        [InlineData("av01.0.05M.08,mp4a.40.2", 40001, "mp4a.40.2", 5000)] //another size of a variant
        [InlineData("av01.0.05M.08,mp4a.40.2", 40000, "flac", 5000)] //other codecs of an audio stream
        [InlineData("av01.0.05M.08,mp4a.40.2", 40000, null, 5000)] //an audio stream without its codecs
        [InlineData("av01.0.05M.08,mp4a.40.2", 40000, "mp4a.40.2", 5001)] //another size of an audio stream
        public void SourcesWithOtherVariantsOrAudioStreamsAreNotEqual(
            string variantCodecs,
            long variantSize,
            string? audioStreamCodecs,
            long audioStreamSize)
        {
            // Setup.
            var videoSource = BuildVideoSource();
            var other = BuildVideoSource(variantCodecs, variantSize, audioStreamCodecs, audioStreamSize);

            // Assert.
            //what the manifest says of the qualities of an Hls source is a part of its value
            Assert.NotEqual(videoSource, other);
        }

        // Helpers.
        private static VideoManifestVideoSource BuildVideoSource(
            string variantCodecs = "av01.0.05M.08,mp4a.40.2",
            long variantSize = 40000,
            string? audioStreamCodecs = "mp4a.40.2",
            long audioStreamSize = 5000) =>
            new(sourceRelativePath: "master.m3u8",
                videoType: VideoType.Hls,
                quality: null,
                totalSourceSize: 45678,
                variants: [new("720p/playlist.m3u8", "720p", variantCodecs, variantSize)],
                audioStreams: [new("audio/playlist.m3u8", audioStreamCodecs, audioStreamSize)],
                additionalFiles: [new("720p/0.ts", SwarmReference.PlainZero, false)],
                directContentReference: SwarmReference.PlainZero);
    }
}
