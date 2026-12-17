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

using Etherna.Sdk.Tools.Video.Serialization;
using Etherna.Sdk.Tools.Video.Serialization.Dtos.Manifest3;
using Etherna.SwarmSdk.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text.Json;

namespace Etherna.Sdk.Tools.Video.Models
{
    /// <summary>
    /// Video Manifest utility class, able to serialize/deserialize to/from json
    /// </summary>
    [SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase")]
    public class VideoManifest(
        float aspectRatio,
        DateTimeOffset createdAt,
        string description,
        TimeSpan duration,
        bool isNsfw,
        string title,
        EthAddress ownerEthAddress,
        string? personalData,
        IEnumerable<VideoManifestVideoSource> videoSources,
        VideoManifestImage? thumbnail,
        IEnumerable<VideoManifestCaptionSource> captionSources,
        DateTimeOffset? updatedAt = null)
    {
        // Properties.
        public float AspectRatio { get; } = aspectRatio;
        public IEnumerable<(SwarmUri Uri, VideoManifestCaptionSource Source)> CaptionSources { get; }
            = captionSources.Select(s => (new SwarmUri($"captions/{s.FileName}", UriKind.Relative), s));
        public DateTimeOffset CreatedAt { get; } = createdAt;
        public string Description { get; } = description;
        public TimeSpan Duration { get; } = duration;
        /// <summary>
        /// Whether the author marked the video as not safe for work, so that an index and a client can leave it out
        /// of their default listings
        /// </summary>
        public bool IsNsfw { get; } = isNsfw;
        public string Title { get; } = title;
        public EthAddress OwnerEthAddress { get; } = ownerEthAddress;
        public VideoManifestPersonalData? PersonalData { get; } = TryParsePersonalData(personalData);
        public string? PersonalDataRaw { get; } = personalData;
        public VideoManifestImage? Thumbnail { get; } = thumbnail;
        public DateTimeOffset? UpdatedAt { get; set; } = updatedAt;
        public IEnumerable<(SwarmUri Uri, VideoManifestVideoSource Metadata)> VideoSources { get; }
            = videoSources.Select(s => (new SwarmUri(
                VideoManifestVideoSource.GetManifestVideoSourceBaseDirectory(s.VideoType) + s.SourceRelativePath,
                UriKind.Relative), s));
        
        // Methods.
        public override bool Equals(object? obj)
        {
            if (ReferenceEquals(this, obj)) return true;
            if (obj is not VideoManifest other) return false;
            return GetType() == other.GetType() &&
                   AspectRatio.Equals(other.AspectRatio) &&
                   CaptionSources.SequenceEqual(other.CaptionSources) &&
                   DateTimeOffset.Equals(CreatedAt, other.CreatedAt) &&
                   string.Equals(Description, other.Description, StringComparison.Ordinal) &&
                   Duration.Equals(other.Duration) &&
                   IsNsfw == other.IsNsfw &&
                   string.Equals(Title, other.Title, StringComparison.Ordinal) &&
                   OwnerEthAddress.Equals(other.OwnerEthAddress) &&
                   EqualityComparer<VideoManifestPersonalData>.Default.Equals(PersonalData, other.PersonalData) &&
                   string.Equals(PersonalDataRaw, other.PersonalDataRaw, StringComparison.Ordinal) &&
                   (Thumbnail?.Equals(other.Thumbnail) ?? other.Thumbnail is null) &&
                   EqualityComparer<DateTimeOffset?>.Default.Equals(UpdatedAt, other.UpdatedAt) &&
                   VideoSources.SequenceEqual(other.VideoSources);
        }

        public override int GetHashCode()
        {
            // UpdatedAt is left out: it can be set, and the hash code of an instance must not change while a set
            // holds it.
            var hashCode = new HashCode();
            hashCode.Add(AspectRatio);
            foreach (var captionSource in CaptionSources)
                hashCode.Add(captionSource);
            hashCode.Add(CreatedAt);
            hashCode.Add(Description, StringComparer.Ordinal);
            hashCode.Add(Duration);
            hashCode.Add(IsNsfw);
            hashCode.Add(Title, StringComparer.Ordinal);
            hashCode.Add(OwnerEthAddress);
            hashCode.Add(PersonalData);
            hashCode.Add(PersonalDataRaw, StringComparer.Ordinal);
            hashCode.Add(Thumbnail);
            foreach (var videoSource in VideoSources)
                hashCode.Add(videoSource);
            return hashCode.ToHashCode();
        }
        
        public string SerializeDetailsManifest()
        {
            var manifestDetails = new Manifest3DetailsDto(
                description: Description,
                aspectRatio: AspectRatio,
                personalData: PersonalDataRaw,
                captions: CaptionSources.Select(s => new Manifest3CaptionSourceDto(
                    s.Source.Label,
                    s.Source.LanguageCode,
                    path: s.Uri)),
                sources: VideoSources.Select(s => new Manifest3VideoSourceDto(
                    type: s.Metadata.VideoType,
                    quality: s.Metadata.Quality,
                    path: s.Uri,
                    size: s.Metadata.TotalSourceSize,
                    //only an Hls source lists the variants and the audio renditions of its master playlist
                    variants: s.Metadata.VideoType == VideoType.Hls ?
                        s.Metadata.Variants.Select(v => new Manifest3VideoSourceVariantDto(
                            path: v.Uri,
                            quality: v.Variant.Quality,
                            codecs: v.Variant.Codecs,
                            size: v.Variant.TotalSourceSize)) :
                        null,
                    audio: s.Metadata.VideoType == VideoType.Hls ?
                        s.Metadata.AudioRenditions.Select(r => new Manifest3VideoSourceAudioRenditionDto(
                            path: r.Uri,
                            size: r.AudioRendition.TotalSourceSize)) :
                        null)));
            return JsonSerializer.Serialize(manifestDetails, ManifestJsonSerializerContext.Default.Manifest3DetailsDto);
        }

        public string SerializePreviewManifest()
        {
            Manifest3ThumbnailDto? thumbnailDto = null;
            if (Thumbnail is not null)
            {
                thumbnailDto = new Manifest3ThumbnailDto(
                    aspectRatio: Thumbnail.AspectRatio,
                    blurhash: Thumbnail.Blurhash,
                    sources: Thumbnail.Sources.Select(s => new Manifest3ThumbnailSourceDto(
                        width: s.Metadata.Width,
                        type: s.Metadata.ImageType,
                        path: s.Uri)));
            }

            var manifestPreview = new Manifest3PreviewDto(
                title: Title,
                createdAt: CreatedAt.ToUnixTimeSeconds(),
                updatedAt: UpdatedAt?.ToUnixTimeSeconds(),
                ownerEthAddress: OwnerEthAddress,
                duration: (long)Duration.TotalSeconds,
                thumbnail: thumbnailDto,
                nsfw: IsNsfw);
            return JsonSerializer.Serialize(manifestPreview, ManifestJsonSerializerContext.Default.Manifest3PreviewDto);
        }
        
        // Helpers.
        private static VideoManifestPersonalData? TryParsePersonalData(string? personalDataRaw)
        {
            if (personalDataRaw is null) return null;
            return VideoManifestPersonalData.TryDeserialize(personalDataRaw, out var personalData)
                ? personalData : null;
        }
    }
}