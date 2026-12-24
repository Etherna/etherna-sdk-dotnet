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
using Etherna.Sdk.Tools.Video.Services;
using Etherna.SwarmSdk.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using System.Threading.Tasks;

namespace Etherna.Sdk.Tools.Video.Serialization
{
    public static class ManifestSerializer
    {
        // Static methods.
        public static (VideoManifest?, ValidationError[]) TryDeserializeManifest1(
            JsonElement manifestJsonElement)
        {
            // Get manifest.
            var (manifestDto, manifestErrors) = TryDeserializeDocument(
                manifestJsonElement,
                PublishedManifestJsonSerializerContext.Default.Manifest1Dto,
                "manifest");
            if (manifestDto is null)
                return (null, manifestErrors);
            
            // Validate manifest.
            var validationErrors = manifestDto.GetValidationErrors();
            if (validationErrors.Length > 0)
                return (null, validationErrors);

            // Build manifest.
            /* A v1 manifest refers its contents directly by reference, the only way to reach them: the references
             * are kept as they are, without reading anything. */
            //video sources
            List<VideoManifestVideoSource> videoSources = [];
            foreach (var videoSourceDto in manifestDto.Sources ?? [])
            {
                videoSources.Add(new VideoManifestVideoSource(
                    videoSourceDto.Quality + ".mp4",
                    VideoType.Mp4,
                    videoSourceDto.Quality,
                    videoSourceDto.Size ?? 100,
                    [],
                    [],
                    [],
                    SwarmReference.FromString(videoSourceDto.Reference)));
            }
            
            //thumbnail
            VideoManifestImage? thumbnail = null;
            if (manifestDto.Thumbnail is not null)
            {
                List<VideoManifestImageSource> imgSources = [];
                foreach (var imgSourceDto in manifestDto.Thumbnail.Sources)
                {
                    imgSources.Add(new VideoManifestImageSource(
                        imgSourceDto.Key.TrimEnd('w') + ".jpg",
                        ImageType.Jpeg,
                        int.Parse(imgSourceDto.Key.TrimEnd('w'), CultureInfo.InvariantCulture),
                        SwarmReference.FromString(imgSourceDto.Value)));
                }

                thumbnail = new VideoManifestImage(
                    manifestDto.Thumbnail.AspectRatio,
                    manifestDto.Thumbnail.Blurhash,
                    imgSources);
            }
            
            //manifest
            return TryBuildManifest(() => VideoManifest.BuildManifestV1(
                manifestDto.Thumbnail?.AspectRatio ?? 1,
                DateTimeOffset.FromUnixTimeMilliseconds(manifestDto.CreatedAt ?? 0),
                manifestDto.Description,
                TimeSpan.FromSeconds(manifestDto.Duration),
                manifestDto.Title,
                manifestDto.OwnerAddress,
                manifestDto.PersonalData,
                videoSources,
                thumbnail,
                manifestDto.UpdatedAt.HasValue ?
                    DateTimeOffset.FromUnixTimeMilliseconds(manifestDto.UpdatedAt.Value) :
                    null));
        }
        
        public static async Task<(VideoManifest?, ValidationError[])> TryDeserializeManifest2Async(
            SwarmReference manifestReference,
            JsonElement previewManifestJsonElement,
            SwarmResourceReader resourceReader,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(resourceReader);
            
            // Get preview manifest.
            var (previewManifestDto, previewErrors) = TryDeserializeDocument(
                previewManifestJsonElement,
                PublishedManifestJsonSerializerContext.Default.Manifest2PreviewDto,
                "preview manifest");
            if (previewManifestDto is null)
                return (null, previewErrors);

            // Get details manifest.
            var (detailsManifestDto, detailsErrors) = TryDeserializeDocument(
                await ReadDocumentAsync($"{manifestReference}/details", resourceReader, cancellationToken).ConfigureAwait(false),
                PublishedManifestJsonSerializerContext.Default.Manifest2DetailsDto,
                "details manifest");
            if (detailsManifestDto is null)
                return (null, detailsErrors);
            
            // Validate manifests.
            List<ValidationError> errors = [];
            errors.AddRange(previewManifestDto.GetValidationErrors());
            errors.AddRange(detailsManifestDto.GetValidationErrors());
            if (errors.Count != 0)
                return (null, errors.ToArray());
            
            // Parse additional data.
            /* The manifest gives its entry points, as paths: their references are not resolved, and the files they
             * lead to (as the segments of an Hls stream playlist) are found by a reader that knows the domain. */
            //captions
            List<VideoManifestCaptionSource> captions = [];
            foreach (var captionDto in detailsManifestDto.Captions ?? [])
            {
                var captionFileName = captionDto.Path.Split(SwarmAddress.Separator).Last();

                captions.Add(new(
                    captionDto.Label,
                    captionDto.Lang,
                    captionFileName,
                    null));
            }
            
            //thumb sources
            VideoManifestImage? thumbnail = null;
            if (previewManifestDto.Thumbnail is not null)
            {
                List<VideoManifestImageSource> thumbnailSources = [];
                foreach (var thumbnailSourceDto in previewManifestDto.Thumbnail.Sources ?? [])
                {
                    var imageType = Enum.Parse<ImageType>(thumbnailSourceDto.Type, true);

                    var fileName = thumbnailSourceDto.Path.Split(SwarmAddress.Separator).Last();
                    if (!Path.HasExtension(fileName))
                        fileName += imageType switch
                        {
                            ImageType.Avif => ".avif",
                            ImageType.Jpeg => ".jpeg",
                            ImageType.Png => ".png",
                            ImageType.Webp => ".webp",
                            _ => throw new InvalidOperationException()
                        };

                    var thumbnailSource = new VideoManifestImageSource(
                        fileName,
                        imageType,
                        thumbnailSourceDto.Width,
                        null);
                    
                    thumbnailSources.Add(thumbnailSource);
                }

                thumbnail = new VideoManifestImage(
                    previewManifestDto.Thumbnail.AspectRatio,
                    previewManifestDto.Thumbnail.Blurhash,
                    thumbnailSources);
            }
                
            //video sources
            List<VideoManifestVideoSource> videoSources = [];
            foreach (var videoSourceDto in detailsManifestDto.Sources ?? [])
            {
                var videoType = Enum.Parse<VideoType>(videoSourceDto.Type, true);

                var sourceDirectoryPath = VideoManifestVideoSource.GetManifestVideoSourceBaseDirectory(videoType);
                if (!videoSourceDto.Path.StartsWith(sourceDirectoryPath, StringComparison.Ordinal))
                    return (null, [new ValidationError(ValidationErrorType.InvalidVideoSource, "Invalid video source path")]);
                var sourceRelativePath = videoSourceDto.Path[sourceDirectoryPath.Length..];

                var videoSource = new VideoManifestVideoSource(
                    sourceRelativePath,
                    videoType,
                    videoSourceDto.Quality,
                    videoSourceDto.Size,
                    [],
                    [],
                    [],
                    null);

                videoSources.Add(videoSource);
            }

            // Build manifest.
            return TryBuildManifest(() => VideoManifest.BuildManifestV2(
                detailsManifestDto.AspectRatio,
                DateTimeOffset.FromUnixTimeSeconds(previewManifestDto.CreatedAt),
                detailsManifestDto.Description,
                TimeSpan.FromSeconds(previewManifestDto.Duration),
                previewManifestDto.Title,
                previewManifestDto.OwnerAddress,
                detailsManifestDto.PersonalData,
                videoSources,
                thumbnail,
                captions,
                previewManifestDto.UpdatedAt.HasValue ?
                    DateTimeOffset.FromUnixTimeSeconds(previewManifestDto.UpdatedAt.Value) :
                    null));
        }

        public static async Task<(VideoManifest?, ValidationError[])> TryDeserializeManifest3Async(
            SwarmReference manifestReference,
            JsonElement previewManifestJsonElement,
            SwarmResourceReader resourceReader,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(resourceReader);
            
            // Get preview manifest.
            var (previewManifestDto, previewErrors) = TryDeserializeDocument(
                previewManifestJsonElement,
                PublishedManifestJsonSerializerContext.Default.Manifest3PreviewDto,
                "preview manifest");
            if (previewManifestDto is null)
                return (null, previewErrors);

            // Get details manifest.
            var (detailsManifestDto, detailsErrors) = TryDeserializeDocument(
                await ReadDocumentAsync($"{manifestReference}/details", resourceReader, cancellationToken).ConfigureAwait(false),
                PublishedManifestJsonSerializerContext.Default.Manifest3DetailsDto,
                "details manifest");
            if (detailsManifestDto is null)
                return (null, detailsErrors);
            
            // Validate manifests.
            List<ValidationError> errors = [];
            errors.AddRange(previewManifestDto.GetValidationErrors());
            errors.AddRange(detailsManifestDto.GetValidationErrors());
            if (errors.Count != 0)
                return (null, errors.ToArray());
            
            // Parse additional data.
            /* The manifest gives its entry points, as paths: their references are not resolved, and the files they
             * lead to (as the streams of an Hls master playlist, and their segments) are found by a reader that knows
             * the domain. */
            //captions
            List<VideoManifestCaptionSource> captions = [];
            foreach (var captionDto in detailsManifestDto.Captions ?? [])
            {
                var captionFileName = captionDto.Path.Split(SwarmAddress.Separator).Last();

                captions.Add(new(
                    captionDto.Label,
                    captionDto.Lang,
                    captionFileName,
                    null));
            }
            
            //thumb sources
            VideoManifestImage? thumbnail = null;
            if (previewManifestDto.Thumbnail is not null)
            {
                List<VideoManifestImageSource> thumbnailSources = [];
                foreach (var thumbnailSourceDto in previewManifestDto.Thumbnail.Sources ?? [])
                {
                    var imageType = Enum.Parse<ImageType>(thumbnailSourceDto.Type, true);

                    var fileName = thumbnailSourceDto.Path.Split(SwarmAddress.Separator).Last();
                    if (!Path.HasExtension(fileName))
                        fileName += imageType switch
                        {
                            ImageType.Avif => ".avif",
                            ImageType.Jpeg => ".jpeg",
                            ImageType.Png => ".png",
                            ImageType.Webp => ".webp",
                            _ => throw new InvalidOperationException()
                        };

                    var thumbnailSource = new VideoManifestImageSource(
                        fileName,
                        imageType,
                        thumbnailSourceDto.Width,
                        null);
                    
                    thumbnailSources.Add(thumbnailSource);
                }

                thumbnail = new VideoManifestImage(
                    previewManifestDto.Thumbnail.AspectRatio,
                    previewManifestDto.Thumbnail.Blurhash,
                    thumbnailSources);
            }
                
            //video sources
            List<VideoManifestVideoSource> videoSources = [];
            foreach (var videoSourceDto in detailsManifestDto.Sources ?? [])
            {
                var videoType = Enum.Parse<VideoType>(videoSourceDto.Type, true);

                var sourceDirectoryPath = VideoManifestVideoSource.GetManifestVideoSourceBaseDirectory(videoType);
                if (!videoSourceDto.Path.StartsWith(sourceDirectoryPath, StringComparison.Ordinal))
                    return (null, [new ValidationError(ValidationErrorType.InvalidVideoSource, "Invalid video source path")]);
                var sourceRelativePath = videoSourceDto.Path[sourceDirectoryPath.Length..];

                //the variants and the audio streams of an Hls source are in its directory too
                List<VideoManifestVideoSourceVariant> variants = [];
                foreach (var variantDto in videoSourceDto.Variants ?? [])
                {
                    if (!variantDto.Path.StartsWith(sourceDirectoryPath, StringComparison.Ordinal))
                        return (null, [new ValidationError(ValidationErrorType.InvalidVideoSource, "Invalid video variant path")]);
                    variants.Add(new VideoManifestVideoSourceVariant(
                        variantDto.Path[sourceDirectoryPath.Length..],
                        variantDto.Quality,
                        variantDto.Codecs,
                        variantDto.Size));
                }
                List<VideoManifestVideoSourceAudio> audioStreams = [];
                foreach (var audioStreamDto in videoSourceDto.Audio ?? [])
                {
                    if (!audioStreamDto.Path.StartsWith(sourceDirectoryPath, StringComparison.Ordinal))
                        return (null, [new ValidationError(ValidationErrorType.InvalidVideoSource, "Invalid audio stream path")]);
                    audioStreams.Add(new VideoManifestVideoSourceAudio(
                        audioStreamDto.Path[sourceDirectoryPath.Length..],
                        audioStreamDto.Codecs,
                        audioStreamDto.Size));
                }

                var videoSource = new VideoManifestVideoSource(
                    sourceRelativePath,
                    videoType,
                    videoSourceDto.Quality,
                    videoSourceDto.Size,
                    variants.ToArray(),
                    audioStreams.ToArray(),
                    [],
                    null);

                videoSources.Add(videoSource);
            }

            // Build manifest.
            //a missing thumbnail is reported by the builder, as any value that breaks a rule of the version
            var (manifest, buildErrors) = TryBuildManifest(() => VideoManifest.BuildManifestV3(
                detailsManifestDto.AspectRatio,
                DateTimeOffset.FromUnixTimeSeconds(previewManifestDto.CreatedAt),
                detailsManifestDto.Description,
                TimeSpan.FromSeconds(previewManifestDto.Duration),
                previewManifestDto.Nsfw,
                previewManifestDto.Title,
                previewManifestDto.OwnerAddress,
                detailsManifestDto.PersonalData,
                videoSources,
                thumbnail!,
                captions,
                previewManifestDto.UpdatedAt.HasValue ?
                    DateTimeOffset.FromUnixTimeSeconds(previewManifestDto.UpdatedAt.Value) :
                    null));

            /* The preview tells a content of audio alone to who reads the previews alone, as a listing does, and the
             * sources of the details tell it to the others: the two agree. */
            if (manifest is not null &&
                manifest.IsAudioOnly != previewManifestDto.AudioOnly)
                return (null, [new ValidationError(
                    ValidationErrorType.InvalidVideoSource,
                    previewManifestDto.AudioOnly ?
                        "The preview tells a content of audio alone, and a source has a video" :
                        "The sources have the audio alone, and the preview doesn't tell it")]);

            return (manifest, buildErrors);
        }

        // Internal methods.
        /// <summary>
        /// Read a json document of a manifest. A document that is not json is given as an undefined element: only a
        /// read that fails throws
        /// </summary>
        internal static async Task<JsonElement> ReadDocumentAsync(
            SwarmAddress address,
            SwarmResourceReader resourceReader,
            CancellationToken cancellationToken)
        {
            var stream = await resourceReader.GetFileStreamAsync(address, cancellationToken).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
            {
                try
                {
                    return await JsonSerializer.DeserializeAsync(
                        stream,
                        PublishedManifestJsonSerializerContext.Default.JsonElement,
                        cancellationToken).ConfigureAwait(false);
                }
                catch (JsonException)
                {
                    return default;
                }
            }
        }

        // Helpers.
        /// <summary>
        /// Build a read manifest with the builder of its schema version, giving what breaks the rules of the version as
        /// the validation errors of the read
        /// </summary>
        private static (VideoManifest?, ValidationError[]) TryBuildManifest(Func<VideoManifest> buildManifest)
        {
            try
            {
                return (buildManifest(), []);
            }
            catch (VideoManifestValidationException e)
            {
                return (null, e.ValidationErrors.ToArray());
            }
            catch (ArgumentOutOfRangeException)
            {
                //the dates and the duration are converted from the numbers of the document, as milliseconds written in
                //place of seconds
                return (null, [new ValidationError(ValidationErrorType.JsonConvert, "A date or the duration is out of range")]);
            }
        }

        /// <summary>
        /// Deserialize a document of a manifest, giving what can't be converted as the validation errors of the read
        /// </summary>
        private static (TDto?, ValidationError[]) TryDeserializeDocument<TDto>(
            JsonElement jsonElement,
            JsonTypeInfo<TDto> jsonTypeInfo,
            string documentName)
            where TDto : class
        {
            if (jsonElement.ValueKind != JsonValueKind.Object)
                return (null, [new ValidationError(ValidationErrorType.JsonConvert, $"The {documentName} is not a json object")]);

            try
            {
                return (jsonElement.Deserialize(jsonTypeInfo), []);
            }
            catch (JsonException e)
            {
                return (null, [new ValidationError(ValidationErrorType.JsonConvert, $"The {documentName} has an invalid value at {e.Path}")]);
            }
        }
    }
}