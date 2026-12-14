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

        // Helpers.
        private static VideoManifestVideoSource BuildVideoSource() =>
            new(sourceRelativePath: "720p/playlist.m3u8",
                videoType: VideoType.Hls,
                quality: "720p",
                totalSourceSize: 45678,
                additionalFiles: [new("720p/0.ts", SwarmReference.PlainZero)],
                directContentReference: SwarmReference.PlainZero);
    }
}
