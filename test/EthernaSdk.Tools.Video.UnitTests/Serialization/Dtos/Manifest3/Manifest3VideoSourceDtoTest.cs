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
using System.Linq;
using Xunit;

namespace Etherna.Sdk.Tools.Video.Serialization.Dtos.Manifest3
{
    public class Manifest3VideoSourceDtoTest
    {
        // Tests.
        [Theory]
        [InlineData(null, null, false)]
        [InlineData(0, null, false)]
        [InlineData(null, 0, false)]
        [InlineData(0, 0, false)]
        [InlineData(1, 0, true)]
        [InlineData(0, 1, true)] //a content of audio alone
        [InlineData(1, 1, true)]
        public void VerifyAnHlsSourceHasVariantsOrAudioStreams(int? variantsCount, int? audioStreamsCount, bool isValid)
        {
            // Setup.
            //the master playlist of an Hls source lists its variants and its audio streams: with neither, a reader
            //has nothing to play
            var videoSource = new Manifest3VideoSourceDto
            {
                Path = "sources/hls/master.m3u8",
                Size = 42,
                Type = "hls",
                Variants = variantsCount is null ?
                    null :
                    Enumerable.Repeat(
                        new Manifest3VideoSourceVariantDto { Path = "sources/hls/720p/playlist.m3u8", Quality = "720p" },
                        variantsCount.Value),
                Audio = audioStreamsCount is null ?
                    null :
                    Enumerable.Repeat(
                        new Manifest3VideoSourceAudioDto { Path = "sources/hls/audio/playlist.m3u8", Size = 10 },
                        audioStreamsCount.Value)
            };

            // Action.
            var errors = videoSource.GetValidationErrors();

            // Assert.
            Assert.Equal(
                isValid ?
                    [] :
                    [new ValidationError(ValidationErrorType.InvalidVideoSource, "Hls video source has neither variants nor audio streams")],
                errors);
        }

        [Theory]
        [InlineData(true, false)]
        [InlineData(false, true)]
        public void VerifyOnlyAnHlsSourceHasVariantsAndAudioStreams(bool hasVariants, bool hasAudio)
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
                    [new Manifest3VideoSourceAudioDto { Path = "sources/mp4/audio/playlist.m3u8" }] :
                    null
            };

            // Action.
            var errors = videoSource.GetValidationErrors();

            // Assert.
            Assert.Equal(
                [new ValidationError(ValidationErrorType.InvalidVideoSource, "Only an Hls video source has variants and audio streams")],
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

        [Theory]
        [InlineData(null, null, "Audio stream has empty path")]
        [InlineData("sources/hls/audio/playlist.m3u8", " ", "Audio stream has empty codecs")]
        public void VerifyTheAudioStreams(string? path, string? codecs, string expectedErrorMessage)
        {
            // Setup.
            var videoSource = new Manifest3VideoSourceDto
            {
                Path = "sources/hls/master.m3u8",
                Size = 42,
                Type = "hls",
                Variants = [new Manifest3VideoSourceVariantDto { Path = "sources/hls/720p/playlist.m3u8", Quality = "720p" }],
                Audio = [new Manifest3VideoSourceAudioDto { Path = path!, Codecs = codecs }]
            };

            // Action.
            var errors = videoSource.GetValidationErrors();

            // Assert.
            Assert.Equal([new ValidationError(ValidationErrorType.InvalidVideoSource, expectedErrorMessage)], errors);
        }
    }
}
