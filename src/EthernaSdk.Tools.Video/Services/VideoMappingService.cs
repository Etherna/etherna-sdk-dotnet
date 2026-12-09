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
using Etherna.Sdk.Tools.Video.Models;
using Etherna.SwarmSdk.Models;
using System;
using System.IO;
using System.Linq;

namespace Etherna.Sdk.Tools.Video.Services
{
    public sealed class VideoMappingService : IVideoMappingService
    {
        // Methods.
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
                        //the segments of an Hls stream are not entry points: they are listed for the mantaray manifest
                        HlsVideoVariant hlsVariant => hlsVariant.HlsSegmentFiles.Select(segment =>
                                new VideoManifestVideoSourceAdditionalFile(
                                    GetManifestRelativePath(video.VideoEncoding, segment),
                                    GetSwarmReference(segment)))
                            .ToArray(),
                        _ => []
                    },
                    GetSwarmReference(variant.EntryFile)));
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
