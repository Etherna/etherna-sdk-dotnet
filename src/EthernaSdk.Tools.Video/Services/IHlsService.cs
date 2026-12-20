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
using Etherna.SwarmSdk.Stores;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Etherna.Sdk.Tools.Video.Services
{
    public interface IHlsService
    {
        /// <summary>
        /// Build the encoding of a master playlist, with every playlist that it lists and their files: the ones of its
        /// variant streams, of its renditions and of its i-frame streams. A playlist that more streams list, and a file
        /// that more playlists list, is read once. The duration of the encoding is the one of its longest video
        /// variant
        /// </summary>
        /// <param name="masterFile">The file of the master playlist</param>
        /// <param name="masterSwarmAddress">The address of the master playlist on Swarm, null when it is not there</param>
        /// <param name="masterPlaylist">The master playlist</param>
        /// <param name="streamResolutions">What the reader of their media knows of the streams that declare no
        /// resolution, and don't tell that they have the audio alone (<see cref="HlsStreamInfo.IsAudioOnly"/>): by the
        /// uri of the stream, as the master playlist lists it, the resolution of its video, null when it has the audio
        /// alone. No other stream is looked for there</param>
        /// <param name="chunkStore">The chunk store of the files on Swarm</param>
        /// <param name="cancellationToken">The cancellation token</param>
        /// <exception cref="FormatException">A playlist is not valid</exception>
        /// <exception cref="InvalidOperationException">A stream tells neither its resolution nor that it has the audio
        /// alone, and <paramref name="streamResolutions"/> has nothing of it. Or no stream has a video</exception>
        Task<HlsVideoEncoding> ParseVideoEncodingFromHlsMasterPlaylistFileAsync(
            FileBase masterFile,
            SwarmAddress? masterSwarmAddress,
            HlsMasterPlaylist masterPlaylist,
            IReadOnlyDictionary<string, (int Width, int Height)?> streamResolutions,
            IReadOnlyChunkStore chunkStore,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Build a variant from its playlist alone, with the files that it lists. What only a master playlist tells of it
        /// is given by the caller
        /// </summary>
        Task<HlsVideoVariant> ParseVideoVariantFromHlsStreamPlaylistFileAsync(
            FileBase streamPlaylistFile,
            SwarmAddress? streamPlaylistSwarmAddress,
            HlsMediaPlaylist streamPlaylist,
            int height,
            int width,
            string? codecs,
            HlsRendition? audioRendition,
            IReadOnlyChunkStore chunkStore,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Read a master playlist. Of a file that is not a playlist, only the start is read
        /// </summary>
        /// <returns>The playlist, null when the file is a media playlist, or not a playlist</returns>
        /// <exception cref="FormatException">The playlist is not valid</exception>
        Task<HlsMasterPlaylist?> TryParseHlsMasterPlaylistFromFileAsync(
            FileBase hlsPlaylist,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// Read a media playlist, of a variant stream or of a rendition. Of a file that is not a playlist, only the start
        /// is read
        /// </summary>
        /// <returns>The playlist, null when the file is a master playlist, or not a playlist</returns>
        /// <exception cref="FormatException">The playlist is not valid</exception>
        Task<HlsMediaPlaylist?> TryParseHlsMediaPlaylistFromFileAsync(
            FileBase hlsPlaylist,
            CancellationToken cancellationToken = default);
    }
}