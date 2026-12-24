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
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Etherna.Sdk.Tools.Video.Serialization.Dtos.Manifest3
{
    [SuppressMessage("Performance", "CA1822:Mark members as static")]
    internal sealed class Manifest3PreviewDto
    {
        // Consts.
        public const int TitleMaxLength = 200;

        // Constructors.
        public Manifest3PreviewDto(
            string title,
            long createdAt,
            long? updatedAt,
            EthAddress ownerEthAddress,
            long duration,
            Manifest3ThumbnailDto? thumbnail,
            bool audioOnly,
            bool nsfw)
        {
            AudioOnly = audioOnly;
            Title = title;
            CreatedAt = createdAt;
            UpdatedAt = updatedAt;
            OwnerAddress = ownerEthAddress;
            Duration = duration;
            Thumbnail = thumbnail;
            Nsfw = nsfw;
        }
#pragma warning disable CS8618 // Non-nullable field must contain a non-null value when exiting constructor. Consider declaring as nullable.
        public Manifest3PreviewDto() { }
#pragma warning restore CS8618 // Non-nullable field must contain a non-null value when exiting constructor. Consider declaring as nullable.

        // Properties.
        public string V => "3.0";
        public string Title { get; set; }
        public long CreatedAt { get; set; }
        public long? UpdatedAt { get; set; }
        public EthAddress OwnerAddress { get; set; }
        public long Duration { get; set; }
        public Manifest3ThumbnailDto? Thumbnail { get; set; }

        /// <summary>
        /// Whether the content has the audio alone: no source of its details has a video. It is written only when
        /// true, so that a listing, which is made of previews, tells it without reading the details
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool AudioOnly { get; set; }

        /// <summary>
        /// Whether the author marked the video as not safe for work. It is written only when true: a manifest
        /// without it is not marked
        /// </summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool Nsfw { get; set; }

        [JsonExtensionData]
        public Dictionary<string, JsonElement>? ExtraElements { get; set; }
        
        // Methods.
        /// <summary>
        /// Get what is not valid in the entries of the document. The builder of the manifest verifies its values
        /// </summary>
        public ValidationError[] GetValidationErrors() => Thumbnail?.GetValidationErrors() ?? [];
    }
}