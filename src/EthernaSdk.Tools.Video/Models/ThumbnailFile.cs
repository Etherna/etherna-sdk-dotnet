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
using Etherna.SwarmSdk.Models;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Etherna.Sdk.Tools.Video.Models
{
    public sealed class ThumbnailFile : FileBase
    {
        // Constructor.
        private ThumbnailFile(
            string blurhash,
            long byteSize,
            string fileName,
            ImageType imageType,
            int height,
            int width,
            UFile universalFile,
            SwarmReference? swarmReference)
            : base(byteSize, fileName, universalFile, swarmReference)
        {
            Blurhash = blurhash;
            Height = height;
            ImageType = imageType;
            Width = width;
        }

        // Static builders.
        /// <summary>
        /// Build a thumbnail file with the data of its image. The SDK decodes no image: the caller reads the
        /// blurhash, the sizes and the type with the image library of its choice.
        /// </summary>
        /// <param name="uFile">The image file</param>
        /// <param name="blurhash">The blurhash of the image</param>
        /// <param name="height">The canvas height (in pixels)</param>
        /// <param name="imageType">The type of the image</param>
        /// <param name="width">The canvas width (in pixels)</param>
        /// <param name="swarmReference">The reference of the file on Swarm, when it is already there</param>
        /// <param name="cancellationToken">The cancellation token</param>
        /// <returns>The thumbnail file</returns>
        public static async Task<ThumbnailFile> BuildNewAsync(
            UFile uFile,
            string blurhash,
            int height,
            ImageType imageType,
            int width,
            SwarmReference? swarmReference = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(blurhash);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
            ArgumentNullException.ThrowIfNull(uFile);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);

            // Get file info.
            var byteSize = await uFile.GetByteSizeAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
            var fileName = await uFile.TryGetFileNameAsync(cancellationToken: cancellationToken).ConfigureAwait(false) ??
                           throw new InvalidOperationException($"Can't get file name from {uFile.FileUri.OriginalUri}");

            return new ThumbnailFile(
                blurhash,
                byteSize,
                fileName,
                imageType,
                height,
                width,
                uFile,
                swarmReference);
        }

        // Properties.
        public float AspectRatio => (float)Width / Height;

        public string Blurhash { get; }

        /// <summary>
        /// Canvas height (in pixels).
        /// </summary>
        public int Height { get; }

        public ImageType ImageType { get; }

        /// <summary>
        /// Canvas width (in pixels).
        /// </summary>
        public int Width { get; }
    }
}
