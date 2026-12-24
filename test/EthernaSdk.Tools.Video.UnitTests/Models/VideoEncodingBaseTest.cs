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

using System;
using Xunit;

namespace Etherna.Sdk.Tools.Video.Models
{
    public class VideoEncodingBaseTest
    {
        // Tests.
        [Fact]
        public void Constructor_ThrowsWithoutVariantsForAnEncodingOfSingleFiles()
        {
            // Assert.
            //only an encoding that has variants with the audio alone, as an Hls one can, plays without a video variant
            Assert.Throws<ArgumentException>(() => new Mp4VideoEncoding(TimeSpan.FromSeconds(12), null, []));
            Assert.Throws<ArgumentException>(() => new UndefinedVideoEncoding(TimeSpan.FromSeconds(12), null, []));
        }
    }
}
