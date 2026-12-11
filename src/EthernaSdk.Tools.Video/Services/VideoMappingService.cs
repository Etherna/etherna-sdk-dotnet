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
using Etherna.Sdk.Tools.UniversalFiles.Extensions;
using Etherna.Sdk.Tools.Video.Models;
using Etherna.SwarmSdk.Manifest;
using Etherna.SwarmSdk.Models;
using Etherna.SwarmSdk.Stores;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Etherna.Sdk.Tools.Video.Services
{
    public sealed class VideoMappingService(
        IHlsService hlsService,
        IUFileProvider uFileProvider)
        : IVideoMappingService
    {
        // Methods.
        public async Task<Models.Video> BuildVideoAsync(
            PublishedVideoManifest publishedManifest,
            IReadOnlyChunkStore chunkStore)
        {
            ArgumentNullException.ThrowIfNull(publishedManifest);

            var manifestReference = publishedManifest.Reference;
            var manifest = publishedManifest.Manifest ??
                throw new InvalidOperationException($"The manifest {manifestReference} is not valid");
            /* A v1 manifest refers its contents directly, and not as files of its own: only the entries of a v2
             * one are reached at their uri in the manifest. */
            if (publishedManifest.SchemaVersion?.Major != 2)
                throw new InvalidOperationException(
                    $"A video is rebuilt from a manifest of schema version 2, and {manifestReference} declares {publishedManifest.SchemaVersion}");
            if (manifest.Thumbnail is null)
                throw new InvalidOperationException($"The manifest {manifestReference} has no thumbnail");

            // Video encoding.
            VideoEncodingBase videoEncoding;
            switch (manifest.VideoSources.Select(s => s.Metadata.VideoType).Distinct().ToArray())
            {
                case [VideoType.Hls]:
                {
                    //the master playlist is the only source without a size
                    var masterAddress = manifest.VideoSources
                        .Single(s => s.Metadata.TotalSourceSize == 0)
                        .Uri.ToSwarmAddress(manifestReference);
                    var masterFile = await uFileProvider.BuildSwarmFileAsync(masterAddress, chunkStore).ConfigureAwait(false);
                    var masterPlaylist = await hlsService.TryParseHlsMasterPlaylistFromFileAsync(masterFile).ConfigureAwait(false) ??
                        throw new InvalidOperationException("Invalid master playlist");

                    videoEncoding = await hlsService.ParseVideoEncodingFromHlsMasterPlaylistFileAsync(
                        manifest.Duration,
                        masterFile,
                        masterAddress,
                        masterPlaylist,
                        chunkStore).ConfigureAwait(false);
                    break;
                }
                case [VideoType.Mp4]:
                {
                    List<SingleFileVideoVariant> variants = [];
                    foreach (var (uri, source) in manifest.VideoSources)
                    {
                        if (source.Quality is null)
                            throw new InvalidOperationException($"The source {uri} declares no quality");

                        //the width comes from the aspect ratio of the manifest, the one of the widest variant: rounded,
                        //it is exact for that variant, so the rebuilt video keeps the ratio
                        var height = int.Parse(source.Quality.TrimEnd('p'), CultureInfo.InvariantCulture);
                        variants.Add(new SingleFileVideoVariant(
                            await uFileProvider.BuildSwarmFileAsync(
                                uri.ToSwarmAddress(manifestReference),
                                chunkStore).ConfigureAwait(false),
                            height,
                            (int)Math.Round(height * manifest.AspectRatio)));
                    }

                    //the directory of the encoding is the one of the mp4 sources in the manifest: a new manifest
                    //lists each source at its path relative to it
                    videoEncoding = new Mp4VideoEncoding(
                        manifest.Duration,
                        new SwarmAddress(
                            manifestReference,
                            VideoManifestVideoSource.GetManifestVideoSourceBaseDirectory(VideoType.Mp4)).ToString(),
                        variants.ToArray());
                    break;
                }
                case []: throw new InvalidOperationException($"The manifest {manifestReference} has no video source");
                case [_]: throw new InvalidOperationException("Unsupported encoding");
                default: throw new InvalidOperationException("Inconsistent encoding");
            }

            // Thumbnails.
            /* The manifest gives the width of each image, and the aspect ratio of the widest one: the height comes
             * from them. It is exact for the widest image, the one a video takes the ratio of its thumbnails from. */
            List<ThumbnailFile> thumbnailFiles = [];
            foreach (var (uri, source) in manifest.Thumbnail.Sources)
            {
                var address = uri.ToSwarmAddress(manifestReference);
                thumbnailFiles.Add(await ThumbnailFile.BuildNewAsync(
                    uFileProvider.BuildNewUFile(new SwarmUUri(address)),
                    manifest.Thumbnail.Blurhash,
                    (int)Math.Round(source.Width / manifest.Thumbnail.AspectRatio),
                    source.ImageType,
                    source.Width,
                    await SwarmAddressResolver.ResolveReferenceAsync(address, chunkStore).ConfigureAwait(false)).ConfigureAwait(false));
            }

            // Subtitles.
            List<SubtitleFile> subtitleFiles = [];
            foreach (var (uri, source) in manifest.CaptionSources)
            {
                var address = uri.ToSwarmAddress(manifestReference);
                subtitleFiles.Add(await SubtitleFile.BuildNewAsync(
                    uFileProvider.BuildNewUFile(new SwarmUUri(address)),
                    source.Label,
                    source.LanguageCode,
                    await SwarmAddressResolver.ResolveReferenceAsync(address, chunkStore).ConfigureAwait(false)).ConfigureAwait(false));
            }

            return new Models.Video(
                manifest.Title,
                manifest.Description,
                subtitleFiles.ToArray(),
                thumbnailFiles.ToArray(),
                videoEncoding);
        }

        public VideoManifest BuildVideoManifest(
            Models.Video video,
            EthAddress ownerEthAddress,
            DateTimeOffset createdAt,
            string? personalData = null,
            DateTimeOffset? updatedAt = null)
        {
            ArgumentNullException.ThrowIfNull(video);

            // Video sources.
            var videoType = video.VideoEncoding switch
            {
                HlsVideoEncoding => VideoType.Hls,
                Mp4VideoEncoding => VideoType.Mp4,
                _ => throw new InvalidOperationException(
                    $"An encoding of type {video.VideoEncoding.GetType().Name} can't be published in a video manifest")
            };
            var videoSources = video.VideoEncoding.Variants.Select(variant =>
                new VideoManifestVideoSource(
                    GetManifestRelativePath(video.VideoEncoding, variant.EntryFile),
                    videoType,
                    variant.QualityLabel,
                    variant.TotalByteSize,
                    variant switch
                    {
                        //the initialization sections and the segments of an Hls stream are not entry points: they are
                        //listed for the mantaray manifest
                        HlsVideoVariant hlsVariant => GetAdditionalFiles(video.VideoEncoding, hlsVariant.MediaFiles),
                        _ => []
                    },
                    GetSwarmReference(variant.EntryFile)));
            if (video.VideoEncoding is HlsVideoEncoding hlsEncoding)
                //an audio rendition is a source after the variants, without quality, that the Dapp recognizes as audio
                //only by its path, and its files are listed as the ones of a stream
                videoSources = videoSources.Concat(hlsEncoding.AudioRenditions.Select(audioRendition =>
                    new VideoManifestVideoSource(
                        GetManifestRelativePath(video.VideoEncoding, audioRendition.PlaylistFile),
                        videoType,
                        null,
                        audioRendition.TotalByteSize,
                        GetAdditionalFiles(video.VideoEncoding, audioRendition.MediaFiles),
                        GetSwarmReference(audioRendition.PlaylistFile))));
            if (video.VideoEncoding.MasterFile is not null)
                videoSources = videoSources.Prepend(new VideoManifestVideoSource(
                    video.VideoEncoding.MasterFile.FileName,
                    videoType,
                    null,
                    0, //need to be 0 with manifest v2, to be recognizable
                    [],
                    GetSwarmReference(video.VideoEncoding.MasterFile)));

            // Thumbnail.
            var thumbnail = new VideoManifestImage(
                video.ThumbnailAspectRatio,
                video.ThumbnailBlurhash,
                video.ThumbnailFiles.Select(thumbnailFile =>
                        new VideoManifestImageSource(
                            thumbnailFile.FileName,
                            thumbnailFile.ImageType,
                            thumbnailFile.Width,
                            GetSwarmReference(thumbnailFile)))
                    .ToArray());

            // Captions.
            var captionSources = video.SubtitleFiles.Select(subtitleFile =>
                new VideoManifestCaptionSource(
                    subtitleFile.Label,
                    subtitleFile.LanguageCode,
                    subtitleFile.FileName,
                    GetSwarmReference(subtitleFile)));

            //the sources are built here, so that a file without its reference is reported by this call
            return new VideoManifest(
                video.AspectRatio,
                createdAt,
                video.Description,
                video.Duration,
                video.Title,
                ownerEthAddress,
                personalData,
                videoSources.ToArray(),
                thumbnail,
                captionSources.ToArray(),
                updatedAt);
        }

        // Helpers.
        private static VideoManifestVideoSourceAdditionalFile[] GetAdditionalFiles(
            VideoEncodingBase videoEncoding,
            IEnumerable<FileBase> files) =>
            files.Select(file => new VideoManifestVideoSourceAdditionalFile(
                    GetManifestRelativePath(videoEncoding, file),
                    GetSwarmReference(file)))
                .ToArray();

        /// <summary>
        /// Get the path of a file of an encoding in the video manifest: the one relative to the directory of the
        /// encoding, with '/' as separator on every system
        /// </summary>
        private static string GetManifestRelativePath(VideoEncodingBase videoEncoding, FileBase file) =>
            videoEncoding.EncodingDirectoryPath is null ?
                file.UUri.OriginalUri :
                //the system joins a relative path with its own separator, while a manifest path is a uri
                Path.GetRelativePath(videoEncoding.EncodingDirectoryPath, file.UUri.OriginalUri)
                    .Replace(Path.DirectorySeparatorChar, '/');

        //the file is named without its uri, which can carry credentials when it is online
        private static SwarmReference GetSwarmReference(FileBase file) =>
            file.SwarmReference ?? throw new InvalidOperationException(
                $"The file {file.FileName} of the video has no Swarm reference: a video is published once its files are on Swarm");
    }
}
