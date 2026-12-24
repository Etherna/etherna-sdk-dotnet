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
using Etherna.Sdk.Tools.Video.Serialization.Dtos.Manifest1;
using Etherna.Sdk.Tools.Video.Serialization.Dtos.Manifest2;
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
    /// The metadata of a published video, or of a content with the audio alone, as a manifest declares them. Each
    /// schema version of the manifest has its own builder, the only way to get an instance: it verifies the values
    /// with the rules of its version, the limits of the texts included. A new manifest is built with the one of the
    /// last version, which is the version the SDK writes
    /// </summary>
    [SuppressMessage("Globalization", "CA1308:Normalize strings to uppercase")]
    public sealed class VideoManifest
    {
        // Consts.
        /// <summary>
        /// The characters a new manifest admits in its description, as its readers do: it is the limit of the last
        /// schema version, not the one of an earlier version read from Swarm
        /// </summary>
        public const int DescriptionMaxLength = Manifest3DetailsDto.DescriptionMaxLength;

        /// <summary>
        /// The characters a new manifest admits in its personal data, as its readers do: it is the limit of the last
        /// schema version, not the one of an earlier version read from Swarm
        /// </summary>
        public const int PersonalDataMaxLength = Manifest3DetailsDto.PersonalDataMaxLength;

        /// <summary>
        /// The characters a new manifest admits in its title, as its readers do: it is the limit of the last schema
        /// version, not the one of an earlier version read from Swarm
        /// </summary>
        public const int TitleMaxLength = Manifest3PreviewDto.TitleMaxLength;

        // Constructor.
        private VideoManifest(
            float? aspectRatio,
            DateTimeOffset createdAt,
            string description,
            TimeSpan duration,
            bool isAudioOnly,
            bool isNsfw,
            string title,
            EthAddress ownerEthAddress,
            string? personalData,
            IEnumerable<VideoManifestVideoSource> videoSources,
            VideoManifestImage? thumbnail,
            IEnumerable<VideoManifestCaptionSource> captionSources,
            DateTimeOffset? updatedAt)
        {
            ArgumentNullException.ThrowIfNull(captionSources);
            ArgumentNullException.ThrowIfNull(videoSources);

            AspectRatio = aspectRatio;
            CaptionSources = captionSources
                .Select(s => (new SwarmUri($"captions/{s.FileName}", UriKind.Relative), s))
                .ToArray();
            CreatedAt = createdAt;
            Description = description;
            Duration = duration;
            IsAudioOnly = isAudioOnly;
            IsNsfw = isNsfw;
            OwnerEthAddress = ownerEthAddress;
            PersonalData = TryParsePersonalData(personalData);
            PersonalDataRaw = personalData;
            Thumbnail = thumbnail;
            Title = title;
            UpdatedAt = updatedAt;
            VideoSources = videoSources
                .Select(s => (new SwarmUri(
                    VideoManifestVideoSource.GetManifestVideoSourceBaseDirectory(s.VideoType) + s.SourceRelativePath,
                    UriKind.Relative), s))
                .ToArray();
        }

        // Builders.
        /// <summary>
        /// Build a manifest read from a document of schema version 1.x, which has no captions, no marker of the videos
        /// not safe for work and no content of audio alone.
        /// </summary>
        internal static VideoManifest BuildManifestV1(
            float aspectRatio,
            DateTimeOffset createdAt,
            string description,
            TimeSpan duration,
            string title,
            EthAddress ownerEthAddress,
            string? personalData,
            IEnumerable<VideoManifestVideoSource> videoSources,
            VideoManifestImage? thumbnail,
            DateTimeOffset? updatedAt = null)
        {
            var manifest = new VideoManifest(
                aspectRatio,
                createdAt,
                description,
                duration,
                false,
                false,
                title,
                ownerEthAddress,
                personalData,
                videoSources,
                thumbnail,
                [],
                updatedAt);
            ThrowIfAny(manifest.GetCommonValidationErrors(
                Manifest1Dto.TitleMaxLength,
                Manifest1Dto.DescriptionMaxLength,
                Manifest1Dto.PersonalDataMaxLength));
            return manifest;
        }

        /// <summary>
        /// Build a manifest read from a document of schema version 2.x, which has no marker of the videos not safe for
        /// work and no content of audio alone.
        /// </summary>
        internal static VideoManifest BuildManifestV2(
            float aspectRatio,
            DateTimeOffset createdAt,
            string description,
            TimeSpan duration,
            string title,
            EthAddress ownerEthAddress,
            string? personalData,
            IEnumerable<VideoManifestVideoSource> videoSources,
            VideoManifestImage? thumbnail,
            IEnumerable<VideoManifestCaptionSource> captionSources,
            DateTimeOffset? updatedAt = null)
        {
            var manifest = new VideoManifest(
                aspectRatio,
                createdAt,
                description,
                duration,
                false,
                false,
                title,
                ownerEthAddress,
                personalData,
                videoSources,
                thumbnail,
                captionSources,
                updatedAt);
            List<ValidationError> errors =
            [
                ..manifest.GetCommonValidationErrors(
                    Manifest2PreviewDto.TitleMaxLength,
                    Manifest2DetailsDto.DescriptionMaxLength,
                    Manifest2DetailsDto.PersonalDataMaxLength),
                ..manifest.GetCreationTimeAndAspectRatioValidationErrors()
            ];
            if (manifest.VideoSources.Count(s => s.Metadata.TotalSourceSize == 0) > 1)
                errors.Add(new ValidationError(ValidationErrorType.InvalidVideoSource, "More than one video source has 0 size"));
            ThrowIfAny(errors);
            return manifest;
        }

        /// <summary>
        /// Build a manifest of schema version 3.0, the one the SDK writes: the manifest it gives is valid for the
        /// readers of that version. A content with no video among its sources has the audio alone
        /// (<see cref="IsAudioOnly"/>).
        /// </summary>
        /// <param name="aspectRatio">The aspect ratio of the video, null for a content of audio alone</param>
        /// <param name="createdAt">The creation date of the video</param>
        /// <param name="description">The description, up to <see cref="DescriptionMaxLength"/> characters</param>
        /// <param name="duration">The duration of the video, at least a second</param>
        /// <param name="isNsfw">Whether the author marked the video as not safe for work</param>
        /// <param name="title">The title, up to <see cref="TitleMaxLength"/> characters</param>
        /// <param name="ownerEthAddress">The address of the owner of the video</param>
        /// <param name="personalData">The personal data of the client publishing the video, if any, up to
        /// <see cref="PersonalDataMaxLength"/> characters</param>
        /// <param name="videoSources">The sources of the content, at least one, and only one of type Hls. The Hls
        /// source of a content of audio alone lists audio streams, and no variants</param>
        /// <param name="thumbnail">The thumbnail</param>
        /// <param name="captionSources">The captions</param>
        /// <param name="updatedAt">The date of the update, when the manifest replaces a published one</param>
        /// <returns>The manifest</returns>
        /// <exception cref="VideoManifestValidationException">
        /// A value breaks the rules of the version. The exception lists every one that does.
        /// </exception>
        public static VideoManifest BuildManifestV3(
            float? aspectRatio,
            DateTimeOffset createdAt,
            string description,
            TimeSpan duration,
            bool isNsfw,
            string title,
            EthAddress ownerEthAddress,
            string? personalData,
            IEnumerable<VideoManifestVideoSource> videoSources,
            VideoManifestImage thumbnail,
            IEnumerable<VideoManifestCaptionSource> captionSources,
            DateTimeOffset? updatedAt = null)
        {
            ArgumentNullException.ThrowIfNull(videoSources);

            //a content has the audio alone when each of its sources has audio streams and no variants: only an Hls
            //source has them, and any other is a video
            var sources = videoSources.ToArray();
            var manifest = new VideoManifest(
                aspectRatio,
                createdAt,
                description,
                duration,
                sources.Length != 0 && sources.All(s => !s.Variants.Any() && s.AudioStreams.Any()),
                isNsfw,
                title,
                ownerEthAddress,
                personalData,
                sources,
                thumbnail,
                captionSources,
                updatedAt);
            manifest.VerifyV3();
            return manifest;
        }

        // Properties.
        /// <summary>
        /// The aspect ratio of the video, null for a content of audio alone, which has no video
        /// </summary>
        public float? AspectRatio { get; }
        public IEnumerable<(SwarmUri Uri, VideoManifestCaptionSource Source)> CaptionSources { get; }
        public DateTimeOffset CreatedAt { get; }
        public string Description { get; }
        public TimeSpan Duration { get; }
        /// <summary>
        /// Whether the content has the audio alone, as a song or a recorded talk: no source of it has a video. Only
        /// a manifest of schema version 3.0 tells it, with an Hls source that lists audio streams and no variants
        /// </summary>
        public bool IsAudioOnly { get; }
        /// <summary>
        /// Whether the author marked the video as not safe for work, so that an index and a client can leave it out
        /// of their default listings
        /// </summary>
        public bool IsNsfw { get; }
        public string Title { get; }
        public EthAddress OwnerEthAddress { get; }
        public VideoManifestPersonalData? PersonalData { get; }
        public string? PersonalDataRaw { get; }
        public VideoManifestImage? Thumbnail { get; }
        public DateTimeOffset? UpdatedAt { get; set; }
        public IEnumerable<(SwarmUri Uri, VideoManifestVideoSource Metadata)> VideoSources { get; }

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
                   IsAudioOnly == other.IsAudioOnly &&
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
            hashCode.Add(IsAudioOnly);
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
        
        public string SerializeDetailsManifest() =>
            JsonSerializer.Serialize(BuildDetailsDto(), ManifestJsonSerializerContext.Default.Manifest3DetailsDto);

        public string SerializePreviewManifest() =>
            JsonSerializer.Serialize(BuildPreviewDto(), ManifestJsonSerializerContext.Default.Manifest3PreviewDto);

        // Internal methods.
        /// <summary>
        /// Verify the manifest with the rules of schema version 3.0, the one it is written with: a manifest read from
        /// an earlier version was verified with the rules of that one.
        /// </summary>
        /// <exception cref="VideoManifestValidationException">A value breaks the rules of the version</exception>
        internal void VerifyV3()
        {
            List<ValidationError> errors =
            [
                ..GetCommonValidationErrors(TitleMaxLength, DescriptionMaxLength, PersonalDataMaxLength),
                ..GetCreationTimeAndAspectRatioValidationErrors()
            ];
            //a content is listed with its thumbnail, a content of audio alone too
            if (Thumbnail is null)
                errors.Add(new ValidationError(ValidationErrorType.MissingThumbnail));
            //an Hls video has one source, its master playlist, which lists the variants and the renditions
            if (VideoSources.Count(s => s.Metadata.VideoType == VideoType.Hls) > 1)
                errors.Add(new ValidationError(ValidationErrorType.InvalidVideoSource, "More than one Hls video source"));
            //the entries are verified as their readers do, on the documents to write
            errors.AddRange(BuildPreviewDto().GetValidationErrors());
            errors.AddRange(BuildDetailsDto().GetValidationErrors());
            ThrowIfAny(errors);
        }

        // Helpers.
        private Manifest3DetailsDto BuildDetailsDto() =>
            new(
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
                    //only an Hls source lists the variants and the audio streams of its master playlist
                    variants: s.Metadata.VideoType == VideoType.Hls ?
                        s.Metadata.Variants.Select(v => new Manifest3VideoSourceVariantDto(
                            path: v.Uri,
                            quality: v.Variant.Quality,
                            codecs: v.Variant.Codecs,
                            size: v.Variant.TotalSourceSize)) :
                        null,
                    audio: s.Metadata.VideoType == VideoType.Hls ?
                        s.Metadata.AudioStreams.Select(r => new Manifest3VideoSourceAudioDto(
                            path: r.Uri,
                            codecs: r.AudioStream.Codecs,
                            size: r.AudioStream.TotalSourceSize)) :
                        null)));

        private Manifest3PreviewDto BuildPreviewDto()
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

            return new Manifest3PreviewDto(
                title: Title,
                createdAt: CreatedAt.ToUnixTimeSeconds(),
                updatedAt: UpdatedAt?.ToUnixTimeSeconds(),
                ownerEthAddress: OwnerEthAddress,
                duration: (long)Duration.TotalSeconds,
                thumbnail: thumbnailDto,
                audioOnly: IsAudioOnly,
                nsfw: IsNsfw);
        }

        /// <summary>
        /// Get what breaks the rules every schema version has, each one with its own limits for the texts
        /// </summary>
        [SuppressMessage("ReSharper", "ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract")]
        private List<ValidationError> GetCommonValidationErrors(
            int titleMaxLength,
            int descriptionMaxLength,
            int personalDataMaxLength)
        {
            List<ValidationError> errors = [];

            //the manifest declares the duration in seconds
            if ((long)Duration.TotalSeconds == 0)
                errors.Add(new ValidationError(ValidationErrorType.MissingDuration));

            if (string.IsNullOrWhiteSpace(Title))
                errors.Add(new ValidationError(ValidationErrorType.MissingTitle));
            else if (Title.Length > titleMaxLength)
                errors.Add(new ValidationError(
                    ValidationErrorType.InvalidTitle,
                    $"Title is too long: {Title.Length} characters, the limit is {titleMaxLength}"));

            if (Description is null)
                errors.Add(new ValidationError(ValidationErrorType.MissingDescription));
            else if (Description.Length > descriptionMaxLength)
                errors.Add(new ValidationError(
                    ValidationErrorType.InvalidDescription,
                    $"Description is too long: {Description.Length} characters, the limit is {descriptionMaxLength}"));

            if (PersonalDataRaw is not null &&
                PersonalDataRaw.Length > personalDataMaxLength)
                errors.Add(new ValidationError(
                    ValidationErrorType.InvalidPersonalData,
                    $"Personal data is too long: {PersonalDataRaw.Length} characters, the limit is {personalDataMaxLength}"));

            if (!VideoSources.Any())
                errors.Add(new ValidationError(ValidationErrorType.InvalidVideoSource, "Missing sources"));

            return errors;
        }

        /// <summary>
        /// Get what breaks the rules on the values a manifest declares from schema version 2.0
        /// </summary>
        private List<ValidationError> GetCreationTimeAndAspectRatioValidationErrors()
        {
            List<ValidationError> errors = [];

            //the manifest declares the creation date in seconds from the unix epoch
            if (CreatedAt.ToUnixTimeSeconds() <= 0)
                errors.Add(new ValidationError(ValidationErrorType.MissingManifestCreationTime));

            //the aspect ratio is the one of the video: a content of audio alone, which only a 3.0 manifest tells, has
            //no video to declare it of
            if (IsAudioOnly ? AspectRatio is not null : AspectRatio is not > 0)
                errors.Add(new ValidationError(ValidationErrorType.InvalidAspectRatio));

            return errors;
        }

        private static void ThrowIfAny(List<ValidationError> errors)
        {
            if (errors.Count != 0)
                throw new VideoManifestValidationException(errors);
        }

        private static VideoManifestPersonalData? TryParsePersonalData(string? personalDataRaw)
        {
            if (personalDataRaw is null) return null;
            return VideoManifestPersonalData.TryDeserialize(personalDataRaw, out var personalData)
                ? personalData : null;
        }
    }
}