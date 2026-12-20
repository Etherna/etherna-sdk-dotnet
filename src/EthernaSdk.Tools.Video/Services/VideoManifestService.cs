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

using Etherna.Sdk.Tools.UniversalFiles;
using Etherna.Sdk.Tools.Video.Extensions;
using Etherna.Sdk.Tools.Video.Models;
using Etherna.Sdk.Tools.Video.Serialization;
using Etherna.SwarmSdk.Hashing;
using Etherna.SwarmSdk.Hashing.Postage;
using Etherna.SwarmSdk.Hashing.Signer;
using Etherna.SwarmSdk.Manifest;
using Etherna.SwarmSdk.Models;
using Etherna.SwarmSdk.Services;
using Etherna.SwarmSdk.Stores;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Etherna.Sdk.Tools.Video.Services
{
    public class VideoManifestService(
        IChunkService chunkService,
        ILogger<VideoManifestService>? logger = null)
        : IVideoManifestService
    {
        // Consts.
        private const string DetailsManifestFileName = "details";
        private const string ManifestContentType = "application/json";
        private const string PreviewManifestFileName = "preview";

        // Fields.
        private readonly ILogger<VideoManifestService> logger = logger ?? NullLogger<VideoManifestService>.Instance;

        // Methods.
        public async Task<SwarmReference> CreateVideoManifestChunksAsync(
            VideoManifest manifest,
            string chunksDirectory,
            bool createDirectory = true,
            IPostageStamper? postageStamper = null,
            ushort compactLevel = 0,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(manifest);

            //a manifest read from an earlier version was verified with its rules, while it is written as a 3.0 one
            manifest.VerifyV3();
            
            //every chunk of the manifest is stamped by the same stamper, and counted in the same buckets, so the
            //compaction spreads them all, and a chunk that repeats across the files is counted once
            postageStamper ??= new PostageStamper(
                new FakeSigner(),
                new PostageStampIssuer(PostageBatch.MaxDepthInstance),
                new MemoryStampStore());
            
            // Serialize manifest.
            var previewManifest = manifest.SerializePreviewManifest();
            var detailsManifest = manifest.SerializeDetailsManifest();
            
            // Get byte arrays.
            var previewManifestByteArray = Encoding.UTF8.GetBytes(previewManifest);
            var detailsManifestByteArray = Encoding.UTF8.GetBytes(detailsManifest);
            
            // Create video manifests chunks.
            var previewManifestHash = await chunkService.WriteDataChunksAsync(
                new LocalDirectoryChunkStore(
                    chunksDirectory,
                    createDirectory),
                previewManifestByteArray,
                postageStamper,
                compactLevel,
                cancellationToken: cancellationToken).ConfigureAwait(false);
            var detailsManifestHash = await chunkService.WriteDataChunksAsync(
                new LocalDirectoryChunkStore(
                    chunksDirectory,
                    createDirectory),
                detailsManifestByteArray,
                postageStamper,
                compactLevel,
                cancellationToken: cancellationToken).ConfigureAwait(false);
            
            // Create mantaray root manifest.
            var chunkStore = new LocalDirectoryChunkStore(chunksDirectory, createDirectory);
            var mantarayManifest = new WritableMantarayManifest(
                chunkStore,
                postageStamper,
                RedundancyLevel.None,
                false,
                compactLevel,
                null);
            
            //add default (preview)
            mantarayManifest.Add(
                MantarayManifestBase.RootPath,
                ManifestEntry.NewDirectory(
                    new Dictionary<string, string>
                    {
                        [ManifestEntry.WebsiteIndexDocPathKey] = PreviewManifestFileName
                    }));
            
            //add preview
            mantarayManifest.Add(
                PreviewManifestFileName,
                ManifestEntry.NewFile(
                    previewManifestHash,
                    new Dictionary<string, string>
                    {
                        [ManifestEntry.ContentTypeKey] = ManifestContentType,
                        [ManifestEntry.FilenameKey] = PreviewManifestFileName
                    }));
            
            //add details
            mantarayManifest.Add(
                DetailsManifestFileName,
                ManifestEntry.NewFile(
                    detailsManifestHash,
                    new Dictionary<string, string>
                    {
                        [ManifestEntry.ContentTypeKey] = ManifestContentType,
                        [ManifestEntry.FilenameKey] = DetailsManifestFileName
                    }));
            
            //add encoded video streams, only if uri is relative
            foreach (var videoSource in manifest.VideoSources.Where(
                         vs => vs.Uri.UriKind == UriKind.Relative))
            {
                mantarayManifest.Add(
                    videoSource.Uri.ToString(),
                    ManifestEntry.NewFile(
                        videoSource.Metadata.ContentSwarmReference ?? throw MissingContentReferenceException(videoSource.Uri),
                        new Dictionary<string, string>
                        {
                            [ManifestEntry.ContentTypeKey] = videoSource.Metadata.MimeContentType,
                            [ManifestEntry.FilenameKey] = videoSource.Metadata.FileName
                        }));

                //add optional additional files, if present (ex. Hls segments)
                foreach (var additionalFile in videoSource.Metadata.AdditionalFiles)
                {
                    mantarayManifest.Add(
                        additionalFile.Uri.ToString(),
                        ManifestEntry.NewFile(
                            additionalFile.File.SwarmReference,
                            new Dictionary<string, string>
                            {
                                [ManifestEntry.ContentTypeKey] = additionalFile.File.MimeContentType,
                                [ManifestEntry.FilenameKey] = additionalFile.File.FileName
                            }));
                }
            }
            
            //add encoded thumbnail files, only if uri is relative
            foreach (var thumbnailSource in manifest.Thumbnail?.Sources.Where(
                         ts => ts.Uri.UriKind == UriKind.Relative) ?? [])
            {
                mantarayManifest.Add(
                    thumbnailSource.Uri.ToString(),
                    ManifestEntry.NewFile(
                        thumbnailSource.Metadata.ContentSwarmReference ?? throw MissingContentReferenceException(thumbnailSource.Uri),
                        new Dictionary<string, string>
                        {
                            [ManifestEntry.ContentTypeKey] = thumbnailSource.Metadata.MimeContentType,
                            [ManifestEntry.FilenameKey] = thumbnailSource.Metadata.FileName
                        }));
            }
            
            //add captions files, only if uri is relative
            foreach (var captionSource in manifest.CaptionSources.Where(
                         cs => cs.Uri.UriKind == UriKind.Relative))
            {
                mantarayManifest.Add(
                    captionSource.Uri.ToString(),
                    ManifestEntry.NewFile(
                        captionSource.Source.ContentSwarmReference ?? throw MissingContentReferenceException(captionSource.Uri),
                        new Dictionary<string, string>
                        {
                            [ManifestEntry.ContentTypeKey] = captionSource.Source.MimeContentType,
                            [ManifestEntry.FilenameKey] = captionSource.Source.FileName
                        }));
            }

            var manifestReference = await mantarayManifest.GetReferenceAsync(
                new Hasher(),
                cancellationToken).ConfigureAwait(false);
            logger.VideoManifestChunksCreated(manifestReference, chunksDirectory);

            return manifestReference;
        }

        public Task<PublishedVideoManifest> GetPublishedVideoManifestAsync(
            SwarmReference manifestReference,
            IReadOnlyChunkStore chunkStore,
            CancellationToken cancellationToken = default) =>
            GetPublishedVideoManifestAsync(
                manifestReference,
                new SwarmResourceReader(chunkService, chunkStore),
                cancellationToken);

        public Task<PublishedVideoManifest> GetPublishedVideoManifestAsync(
            SwarmReference manifestReference,
            IUFileProvider uFileProvider,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(uFileProvider);

            return GetPublishedVideoManifestAsync(
                manifestReference,
                new SwarmResourceReader(uFileProvider),
                cancellationToken);
        }

        // Helpers.
        /// <summary>
        /// Build the result of reading a manifest whose root document doesn't give even its schema version
        /// </summary>
        private PublishedVideoManifest BuildUnversionedManifest(SwarmReference manifestReference, string errorMessage)
        {
            var manifest = new PublishedVideoManifest(
                manifestReference,
                null,
                [new ValidationError(ValidationErrorType.JsonConvert, errorMessage)]);
            logger.PublishedVideoManifestRead(manifestReference, null, manifest.ValidationErrors.Count);

            return manifest;
        }

        private async Task<PublishedVideoManifest> GetPublishedVideoManifestAsync(
            SwarmReference manifestReference,
            SwarmResourceReader resourceReader,
            CancellationToken cancellationToken)
        {
            var rootManifestJsonElement = await ManifestSerializer.ReadDocumentAsync(
                manifestReference,
                resourceReader,
                cancellationToken).ConfigureAwait(false);
            if (rootManifestJsonElement.ValueKind != JsonValueKind.Object)
                return BuildUnversionedManifest(manifestReference, "The manifest is not a json object");

            // Find version.
            string? versionStr;
            try
            {
                versionStr = rootManifestJsonElement.TryGetProperty("v", out var jsonVersion) ?
                    (jsonVersion.ValueKind == JsonValueKind.String ? jsonVersion.GetString() : null) :
                    "1.0"; //first version didn't have an identifier
            }
            catch (InvalidOperationException)
            {
                //a string with an incomplete unicode escape can't be decoded
                versionStr = null;
            }
            if (!Version.TryParse(versionStr, out var version))
                return BuildUnversionedManifest(manifestReference, $"Invalid manifest version: {versionStr}");

            // Deserialize document.
            var (videoManifest, errors) = version.Major switch
            {
                1 => ManifestSerializer.TryDeserializeManifest1(rootManifestJsonElement),
                2 => await ManifestSerializer.TryDeserializeManifest2Async(
                    manifestReference,
                    rootManifestJsonElement,
                    resourceReader,
                    cancellationToken).ConfigureAwait(false),
                3 => await ManifestSerializer.TryDeserializeManifest3Async(
                    manifestReference,
                    rootManifestJsonElement,
                    resourceReader,
                    cancellationToken).ConfigureAwait(false),
                _ => (null, [new ValidationError(ValidationErrorType.UnsupportedManifestVersion, $"Unsupported manifest version: {version}")])
            };

            var publishedManifest = new PublishedVideoManifest(manifestReference, videoManifest, errors, version);
            logger.PublishedVideoManifestRead(manifestReference, version, publishedManifest.ValidationErrors.Count);

            return publishedManifest;
        }

        /// <summary>
        /// The manifest to write needs the reference of every content, which a manifest read from Swarm doesn't
        /// resolve: it can't be written again as it is.
        /// </summary>
        private static InvalidOperationException MissingContentReferenceException(SwarmUri entryUri) =>
            new($"The manifest entry {entryUri} has no content reference to write");
    }
}