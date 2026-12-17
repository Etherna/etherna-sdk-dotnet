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

using Etherna.Sdk.Tools.Video.Models;
using Xunit;

namespace Etherna.Sdk.Tools.Video.Serialization.Dtos.Manifest3
{
    public class Manifest3VideoSourceDtoTest
    {
        // Tests.
        [Fact]
        public void VerifyAnHlsSourceHasVariants()
        {
            // Setup.
            //the master playlist of an Hls source lists its variants, without which a reader has no quality to offer
            var videoSource = new Manifest3VideoSourceDto
            {
                Path = "sources/hls/master.m3u8",
                Size = 42,
                Type = "hls",
                Audio = [new Manifest3VideoSourceAudioRenditionDto { Path = "sources/hls/audio/playlist.m3u8", Size = 10 }]
            };

            // Action.
            var errors = videoSource.GetValidationErrors();

            // Assert.
            Assert.Equal([new ValidationError(ValidationErrorType.InvalidVideoSource, "Hls video source has no variants")], errors);
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, true)]
        public void VerifyOnlyAnHlsSourceHasVariantsAndAudioRenditions(bool hasVariants, bool hasAudio)
        {
            // Setup.
            var videoSource = new Manifest3VideoSourceDto
            {
                Path = "sources/mp4/720p.mp4",
                Quality = "720p",
                Size = 42,
                Type = "mp4",
                Variants = hasVariants ?
                    [new Manifest3VideoSourceVariantDto { Path = "sources/mp4/720p/playlist.m3u8", Quality = "720p" }] :
                    null,
                Audio = hasAudio ?
                    [new Manifest3VideoSourceAudioRenditionDto { Path = "sources/mp4/audio/playlist.m3u8" }] :
                    null
            };

            // Action.
            var errors = videoSource.GetValidationErrors();

            // Assert.
            Assert.Equal(
                [new ValidationError(ValidationErrorType.InvalidVideoSource, "Only an Hls video source has variants and audio renditions")],
                errors);
        }

        [Theory]
        [InlineData(null, "720p", null, "Video variant has empty path")]
        [InlineData("sources/hls/720p/playlist.m3u8", null, null, "Video variant has empty quality")]
        [InlineData("sources/hls/720p/playlist.m3u8", " ", null, "Video variant has empty quality")]
        [InlineData("sources/hls/720p/playlist.m3u8", "720p", " ", "Video variant has empty codecs")]
        public void VerifyTheVariants(string? path, string? quality, string? codecs, string expectedErrorMessage)
        {
            // Setup.
            var videoSource = new Manifest3VideoSourceDto
            {
                Path = "sources/hls/master.m3u8",
                Size = 42,
                Type = "hls",
                Variants = [new Manifest3VideoSourceVariantDto { Path = path!, Quality = quality!, Codecs = codecs }]
            };

            // Action.
            var errors = videoSource.GetValidationErrors();

            // Assert.
            Assert.Equal([new ValidationError(ValidationErrorType.InvalidVideoSource, expectedErrorMessage)], errors);
        }

        [Fact]
        public void VerifyTheAudioRenditions()
        {
            // Setup.
            var videoSource = new Manifest3VideoSourceDto
            {
                Path = "sources/hls/master.m3u8",
                Size = 42,
                Type = "hls",
                Variants = [new Manifest3VideoSourceVariantDto { Path = "sources/hls/720p/playlist.m3u8", Quality = "720p" }],
                Audio = [new Manifest3VideoSourceAudioRenditionDto()]
            };

            // Action.
            var errors = videoSource.GetValidationErrors();

            // Assert.
            Assert.Equal([new ValidationError(ValidationErrorType.InvalidVideoSource, "Audio rendition has empty path")], errors);
        }
    }
}
