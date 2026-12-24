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
using System.Threading;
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
            IReadOnlyChunkStore chunkStore,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(publishedManifest);

            var manifestReference = publishedManifest.Reference;
            var manifest = publishedManifest.Manifest ??
                throw new InvalidOperationException($"The manifest {manifestReference} is not valid");
            /* A v1 manifest refers its contents directly, and not as files of its own: only the entries of a v2 or a
             * v3 one are reached at their uri in the manifest. */
            var schemaMajorVersion = publishedManifest.SchemaVersion?.Major;
            if (schemaMajorVersion is not (2 or 3))
                throw new InvalidOperationException(
                    $"A video is rebuilt from a manifest of schema version 2 or 3, and {manifestReference} declares {publishedManifest.SchemaVersion}");
            if (manifest.Thumbnail is null)
                throw new InvalidOperationException($"The manifest {manifestReference} has no thumbnail");

            // Video encoding.
            VideoEncodingBase videoEncoding;
            switch (manifest.VideoSources.Select(s => s.Metadata.VideoType).Distinct().ToArray())
            {
                case [VideoType.Hls]:
                {
                    //the master playlist is the only source of a v3 manifest, and the only one without a size in a v2
                    //one, which lists the playlists of the streams and of the audio renditions too
                    var masterSource = schemaMajorVersion == 2 ?
                        manifest.VideoSources.Single(s => s.Metadata.TotalSourceSize == 0) :
                        manifest.VideoSources.Single();
                    var masterAddress = masterSource.Uri.ToSwarmAddress(manifestReference);
                    var masterFile = await uFileProvider.BuildSwarmFileAsync(
                        masterAddress,
                        chunkStore,
                        cancellationToken).ConfigureAwait(false);
                    var masterPlaylist = await hlsService.TryParseHlsMasterPlaylistFromFileAsync(
                            masterFile,
                            cancellationToken).ConfigureAwait(false) ??
                        throw new InvalidOperationException("Invalid master playlist");

                    /* A stream that declares no resolution, and doesn't tell that it has the audio alone, is a variant
                     * of the video when the manifest lists it as one: its quality gives the height. Any other has the
                     * audio alone. */
                    var qualities = (schemaMajorVersion == 2 ?
                            manifest.VideoSources.Select(s => (s.Uri, Quality: s.Metadata.Quality)) :
                            masterSource.Metadata.Variants.Select(v => (v.Uri, Quality: (string?)v.Variant.Quality)))
                        .Where(v => v.Quality is not null)
                        .DistinctBy(v => v.Uri.ToSwarmAddress(manifestReference))
                        .ToDictionary(v => v.Uri.ToSwarmAddress(manifestReference), v => v.Quality!);
                    Dictionary<string, (int Width, int Height)?> streamResolutions = new(StringComparer.Ordinal);
                    foreach (var stream in masterPlaylist.Streams.Where(s => s is { Height: null, IsAudioOnly: false }))
                        streamResolutions[stream.Uri] = qualities.TryGetValue(
                            HlsService.CombinePlaylistAddress(masterAddress, stream.Uri)!.Value,
                            out var quality) ?
                            GetResolution(quality, manifest.AspectRatio) :
                            null;

                    var hlsEncoding = await hlsService.ParseVideoEncodingFromHlsMasterPlaylistFileAsync(
                        masterFile,
                        masterAddress,
                        masterPlaylist,
                        streamResolutions,
                        chunkStore,
                        cancellationToken).ConfigureAwait(false);

                    //a manifest declares the duration in whole seconds, and not always the ones of the playlists: the
                    //rebuilt video keeps its own
                    videoEncoding = new HlsVideoEncoding(
                        manifest.Duration,
                        hlsEncoding.EncodingDirectoryPath,
                        hlsEncoding.MasterFile,
                        hlsEncoding.Variants.Cast<HlsVideoVariant>().ToArray(),
                        hlsEncoding.AudioVariants.ToArray(),
                        hlsEncoding.Renditions.ToArray(),
                        hlsEncoding.IFramePlaylists.ToArray());
                    break;
                }
                case [VideoType.Mp4]:
                {
                    List<SingleFileVideoVariant> variants = [];
                    foreach (var (uri, source) in manifest.VideoSources)
                    {
                        if (source.Quality is null)
                            throw new InvalidOperationException($"The source {uri} declares no quality");

                        var (width, height) = GetResolution(source.Quality, manifest.AspectRatio);
                        variants.Add(new SingleFileVideoVariant(
                            await uFileProvider.BuildSwarmFileAsync(
                                uri.ToSwarmAddress(manifestReference),
                                chunkStore,
                                cancellationToken).ConfigureAwait(false),
                            height,
                            width));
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
                    await SwarmAddressResolver.ResolveReferenceAsync(
                        address,
                        chunkStore,
                        cancellationToken: cancellationToken).ConfigureAwait(false),
                    cancellationToken).ConfigureAwait(false));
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
                    await SwarmAddressResolver.ResolveReferenceAsync(
                        address,
                        chunkStore,
                        cancellationToken: cancellationToken).ConfigureAwait(false),
                    cancellationToken).ConfigureAwait(false));
            }

            return new Models.Video(
                manifest.Title,
                manifest.Description,
                manifest.IsNsfw,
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
            VideoManifestVideoSource[] videoSources = video.VideoEncoding switch
            {
                //an Hls encoding has one source, its master playlist, with the variants and the audio streams it lists,
                //each with the bytes of its files: what a whole view weighs at each quality, and a whole listening. An
                //audio stream is an audio rendition, or a variant with the audio alone: more of them can have the same
                //playlist, which is listed once. Every playlist of the encoding, with its initialization sections and
                //its segments, is not an entry point, and it is listed for the mantaray manifest: also the ones that
                //the manifest doesn't tell, as the subtitles and the i-frame streams, which a player finds in the
                //master playlist. The size of the source is the one of the whole encoding
                HlsVideoEncoding hlsEncoding =>
                [
                    new VideoManifestVideoSource(
                        hlsEncoding.MasterFile.FileName,
                        VideoType.Hls,
                        null,
                        hlsEncoding.TotalByteSize,
                        hlsEncoding.Variants.Cast<HlsVideoVariant>()
                            .Select(variant => new VideoManifestVideoSourceVariant(
                                GetManifestRelativePath(hlsEncoding, variant.EntryFile),
                                variant.QualityLabel,
                                variant.Codecs,
                                variant.TotalByteSize))
                            .ToArray(),
                        hlsEncoding.Renditions.Where(rendition => rendition.Type == HlsRenditionType.Audio)
                            .Concat<HlsStreamBase>(hlsEncoding.AudioVariants)
                            .DistinctBy(audioStream => audioStream.PlaylistFile.UUri)
                            .Select(audioStream => new VideoManifestVideoSourceAudio(
                                GetManifestRelativePath(hlsEncoding, audioStream.PlaylistFile),
                                //the master playlist declares the codecs of a variant stream, and not the ones of a
                                //rendition: a stream has the ones of the variant with the audio alone of its playlist
                                hlsEncoding.AudioVariants
                                    .FirstOrDefault(v => v.PlaylistFile.UUri.Equals(audioStream.PlaylistFile.UUri))
                                    ?.Codecs,
                                audioStream.TotalByteSize))
                            .ToArray(),
                        hlsEncoding.PlaylistFiles
                            .Select(file => new VideoManifestVideoSourceAdditionalFile(
                                GetManifestRelativePath(hlsEncoding, file),
                                GetSwarmReference(file),
                                isPlaylist: true))
                            .Concat(hlsEncoding.MediaFiles.Select(file => new VideoManifestVideoSourceAdditionalFile(
                                GetManifestRelativePath(hlsEncoding, file),
                                GetSwarmReference(file),
                                isPlaylist: false)))
                            .ToArray(),
                        GetSwarmReference(hlsEncoding.MasterFile))
                ],
                Mp4VideoEncoding mp4Encoding => mp4Encoding.Variants.Select(variant =>
                        new VideoManifestVideoSource(
                            GetManifestRelativePath(mp4Encoding, variant.EntryFile),
                            VideoType.Mp4,
                            variant.QualityLabel,
                            variant.TotalByteSize,
                            [],
                            [],
                            [],
                            GetSwarmReference(variant.EntryFile)))
                    .ToArray(),
                _ => throw new InvalidOperationException(
                    $"An encoding of type {video.VideoEncoding.GetType().Name} can't be published in a video manifest")
            };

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

            //the captions are built here, so that a file without its reference is reported by this call
            return VideoManifest.BuildManifestV3(
                video.AspectRatio,
                createdAt,
                video.Description,
                video.Duration,
                video.IsNsfw,
                video.Title,
                ownerEthAddress,
                personalData,
                videoSources,
                thumbnail,
                captionSources.ToArray(),
                updatedAt);
        }

        // Helpers.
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

        /// <summary>
        /// Get the resolution of a video from its quality in a manifest, which gives the height. The width comes from the
        /// aspect ratio of the manifest, the one of the widest variant: rounded, it is exact for that variant, so the
        /// rebuilt video keeps the ratio
        /// </summary>
        private static (int Width, int Height) GetResolution(string quality, float? aspectRatio)
        {
            //the builder of a manifest refuses a video that declares no aspect ratio
            var ratio = aspectRatio ??
                throw new InvalidOperationException("The manifest lists a video, and declares no aspect ratio");
            var height = int.Parse(quality.TrimEnd('p'), CultureInfo.InvariantCulture);
            return ((int)Math.Round(height * ratio), height);
        }

        //the file is named without its uri, which can carry credentials when it is online
        private static SwarmReference GetSwarmReference(FileBase file) =>
            file.SwarmReference ?? throw new InvalidOperationException(
                $"The file {file.FileName} of the video has no Swarm reference: a video is published once its files are on Swarm");
    }
}
