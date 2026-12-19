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
            var audioRendition = new HlsAudioRendition(BuildFileHelper("audio.m3u8"), [BuildFileHelper("audio.ts")]);
            var variant = new HlsVideoVariant(
                BuildFileHelper("720p.m3u8"),
                [BuildFileHelper("720p.ts")],
                720,
                1280,
                null,
                audioRendition);

            HlsVideoEncoding BuildEncodingHelper(HlsAudioRendition[] audioRenditions) =>
                new(TimeSpan.FromSeconds(12), null, BuildFileHelper("master.m3u8"), [variant], audioRenditions);

            // Assert.
            Assert.Same(audioRendition, Assert.Single(BuildEncodingHelper([audioRendition]).AudioRenditions));
            Assert.Throws<ArgumentException>(() => BuildEncodingHelper([]));
        }

        // Helpers.
        private static FileBase BuildFileHelper(string fileName) =>
            new(
                10,
                fileName,
                new UFileProvider(new Mock<IHttpClientFactory>().Object).BuildNewUFile(new BasicUUri(fileName)),
                null);
    }
}
