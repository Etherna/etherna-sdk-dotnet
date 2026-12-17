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
using System;
using System.Linq;
using Xunit;

namespace Etherna.Sdk.Tools.Video.Serialization.Dtos.Manifest3
{
    public class Manifest3DetailsDtoTest
    {
        // Tests.
        [Theory]
        [InlineData(new[] { "hls", "hls" }, true)]
        [InlineData(new[] { "HLS", "hls" }, true)] //the type is read whatever its case
        [InlineData(new[] { "mp4", "mp4" }, false)]
        public void VerifyASingleHlsSource(string[] sourceTypes, bool isRefused)
        {
            // Setup.
            var manifestDetails = new Manifest3DetailsDto
            {
                AspectRatio = 1.5f,
                Description = "Description",
                Sources = sourceTypes.Select((type, i) => new Manifest3VideoSourceDto
                    {
                        Path = $"sources/{type}/{i}",
                        Size = 42,
                        Type = type,
                        Variants = string.Equals(type, "hls", StringComparison.OrdinalIgnoreCase) ?
                            [new Manifest3VideoSourceVariantDto { Path = $"sources/{type}/{i}/playlist.m3u8", Quality = "720p" }] :
                            null
                    })
                    .ToArray()
            };

            // Action.
            var errors = manifestDetails.GetValidationErrors();

            // Assert.
            //an Hls video has one source, its master playlist
            Assert.Equal(
                isRefused ? [new ValidationError(ValidationErrorType.InvalidVideoSource, "More than one Hls video source")] : [],
                errors);
        }
    }
}
