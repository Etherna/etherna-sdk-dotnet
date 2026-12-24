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
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Etherna.Sdk.Tools.Video.Serialization.Dtos.Manifest3
{
    [SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase")]
    [SuppressMessage("Performance", "CA1822:Mark members as static")]
    internal sealed class Manifest3VideoSourceDto
    {
        // Constructors.
        public Manifest3VideoSourceDto(
            VideoType type,
            string? quality,
            SwarmUri path,
            long size,
            IEnumerable<Manifest3VideoSourceVariantDto>? variants,
            IEnumerable<Manifest3VideoSourceAudioDto>? audio)
        {
            Audio = audio;
            Quality = quality;
            Path = path.ToString();
            Size = size;
            Type = type.ToString().ToLowerInvariant();
            Variants = variants;
        }
#pragma warning disable CS8618 // Non-nullable field must contain a non-null value when exiting constructor. Consider declaring as nullable.
        public Manifest3VideoSourceDto() { }
#pragma warning restore CS8618 // Non-nullable field must contain a non-null value when exiting constructor. Consider declaring as nullable.

        // Properties.
        public string Type { get; set; }
        public string? Quality { get; set; }
        public string Path { get; set; }
        public long Size { get; set; }

        //of an Hls source, as its master playlist lists them
        public IEnumerable<Manifest3VideoSourceVariantDto>? Variants { get; set; }
        public IEnumerable<Manifest3VideoSourceAudioDto>? Audio { get; set; }

        [JsonExtensionData]
        public Dictionary<string, JsonElement>? ExtraElements { get; set; }

        // Methods.
        [SuppressMessage("ReSharper", "ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract")]
        public ValidationError[] GetValidationErrors()
        {
            var errors = new List<ValidationError>();

            if (Path is null ||
                SwarmUri.FromString(Path) is { UriKind: UriKind.Relative, HasPath: false })
                errors.Add(new ValidationError(ValidationErrorType.InvalidVideoSource, "Video source has empty path"));

            if (Quality is not null &&
                string.IsNullOrWhiteSpace(Quality))
                errors.Add(new ValidationError(ValidationErrorType.InvalidVideoSource, "Video source has empty quality"));

            if (string.IsNullOrWhiteSpace(Type))
                errors.Add(new ValidationError(ValidationErrorType.InvalidVideoSource, "Video source has empty type"));
            else if (!Enum.TryParse<VideoType>(Type, true, out var videoType) ||
                     !Enum.IsDefined(videoType))
                errors.Add(new ValidationError(ValidationErrorType.InvalidVideoSource, "Video source has unknown type"));

            //an Hls source lists the variants and the audio streams of its master playlist, at least one of them:
            //with no variants it has the audio alone. No other source has them
            if (string.Equals(Type, nameof(VideoType.Hls), StringComparison.OrdinalIgnoreCase))
            {
                if ((Variants is null || !Variants.Any()) &&
                    (Audio is null || !Audio.Any()))
                    errors.Add(new ValidationError(
                        ValidationErrorType.InvalidVideoSource,
                        "Hls video source has neither variants nor audio streams"));
            }
            else if (Variants is not null || Audio is not null)
                errors.Add(new ValidationError(
                    ValidationErrorType.InvalidVideoSource,
                    "Only an Hls video source has variants and audio streams"));
            foreach (var variant in Variants ?? [])
                errors.AddRange(variant?.GetValidationErrors() ??
                    [new ValidationError(ValidationErrorType.InvalidVideoSource, "Video variant is null")]);
            foreach (var audioStream in Audio ?? [])
                errors.AddRange(audioStream?.GetValidationErrors() ??
                    [new ValidationError(ValidationErrorType.InvalidVideoSource, "Audio stream is null")]);

            return errors.ToArray();
        }
    }
}
