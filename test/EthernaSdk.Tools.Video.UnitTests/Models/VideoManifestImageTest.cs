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
    public class VideoManifestImageTest
    {
        // Tests.
        [Fact]
        public void EqualInstancesHaveEqualHashCodes()
        {
            // Setup.
            var image = BuildImage();
            var other = BuildImage();

            // Assert.
            Assert.Equal(image, other);
            Assert.Equal(image.GetHashCode(), other.GetHashCode());
        }

        // Helpers.
        private static VideoManifestImage BuildImage() =>
            new(aspectRatio: 1.5f,
                blurhash: "UcGkx38v?CKhoej[j[jtM|bHs:jZjaj[j@ay",
                sources: [new VideoManifestImageSource("720.png", ImageType.Png, 720, SwarmReference.PlainZero)]);
    }
}
