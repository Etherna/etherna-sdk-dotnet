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
using Etherna.SwarmSdk.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Etherna.Sdk.Tools.Video.Serialization.Dtos.Manifest3
{
    internal sealed class Manifest3VideoSourceVariantDto
    {
        // Constructors.
        public Manifest3VideoSourceVariantDto(
            SwarmUri path,
            string quality,
            string? codecs,
            long size)
        {
            Codecs = codecs;
            Path = path.ToString();
            Quality = quality;
            Size = size;
        }
#pragma warning disable CS8618 // Non-nullable field must contain a non-null value when exiting constructor. Consider declaring as nullable.
        public Manifest3VideoSourceVariantDto() { }
#pragma warning restore CS8618 // Non-nullable field must contain a non-null value when exiting constructor. Consider declaring as nullable.

        // Properties.
        public string Path { get; set; }
        public string Quality { get; set; }
        public string? Codecs { get; set; }
        public long Size { get; set; }

        [JsonExtensionData]
        public Dictionary<string, JsonElement>? ExtraElements { get; set; }

        // Methods.
        [SuppressMessage("ReSharper", "ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract")]
        public ValidationError[] GetValidationErrors()
        {
            var errors = new List<ValidationError>();

            if (Path is null ||
                SwarmUri.FromString(Path) is { UriKind: UriKind.Relative, HasPath: false })
                errors.Add(new ValidationError(ValidationErrorType.InvalidVideoSource, "Video variant has empty path"));

            if (string.IsNullOrWhiteSpace(Quality))
                errors.Add(new ValidationError(ValidationErrorType.InvalidVideoSource, "Video variant has empty quality"));

            if (Codecs is not null &&
                string.IsNullOrWhiteSpace(Codecs))
                errors.Add(new ValidationError(ValidationErrorType.InvalidVideoSource, "Video variant has empty codecs"));

            return errors.ToArray();
        }
    }
}
