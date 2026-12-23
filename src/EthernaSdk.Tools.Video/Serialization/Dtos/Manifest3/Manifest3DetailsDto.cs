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
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Etherna.Sdk.Tools.Video.Serialization.Dtos.Manifest3
{
    [SuppressMessage("Performance", "CA1822:Mark members as static")]
    internal sealed class Manifest3DetailsDto
    {
        // Consts.
        public const int DescriptionMaxLength = 5000;
        public const int PersonalDataMaxLength = 200;

        // Constructors.
        public Manifest3DetailsDto(
            string description,
            float? aspectRatio,
            string? personalData,
            IEnumerable<Manifest3CaptionSourceDto> captions,
            IEnumerable<Manifest3VideoSourceDto> sources)
        {
            Description = description;
            AspectRatio = aspectRatio;
            PersonalData = personalData;
            Captions = captions;
            Sources = sources;
        }
#pragma warning disable CS8618 // Non-nullable field must contain a non-null value when exiting constructor. Consider declaring as nullable.
        public Manifest3DetailsDto() { }
#pragma warning restore CS8618 // Non-nullable field must contain a non-null value when exiting constructor. Consider declaring as nullable.

        // Properties.
        //from v3.0
        public string Description { get; set; }

        /// <summary>
        /// The aspect ratio of the video. A content of audio alone has none, and leaves it out
        /// </summary>
        public float? AspectRatio { get; set; }
        public string? PersonalData { get; set; }
        public IEnumerable<Manifest3VideoSourceDto> Sources { get; set; }
        public IEnumerable<Manifest3CaptionSourceDto>? Captions { get; set; }

        [JsonExtensionData]
        public Dictionary<string, JsonElement>? ExtraElements { get; set; }
        
        // Methods.
        /// <summary>
        /// Get what is not valid in the entries of the document. The builder of the manifest verifies its values
        /// </summary>
        [SuppressMessage("ReSharper", "ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract")]
        public ValidationError[] GetValidationErrors()
        {
            var errors = new List<ValidationError>();

            foreach (var caption in Captions ?? [])
                errors.AddRange(caption?.GetValidationErrors() ??
                    [new ValidationError(ValidationErrorType.JsonConvert, "Caption is null")]);
            
            foreach (var source in Sources ?? [])
                errors.AddRange(source?.GetValidationErrors() ??
                    [new ValidationError(ValidationErrorType.InvalidVideoSource, "Video source is null")]);
            
            return errors.ToArray();
        }
    }
}