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
using Etherna.Sdk.Tools.Video.Serialization;
using Etherna.SwarmSdk.Models;
using Etherna.SwarmSdk.Stores;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Etherna.Sdk.Tools.Video.Services
{
    public class HlsService(
        IUFileProvider uFileProvider)
        : IHlsService
    {
        // Methods.
        public async Task<HlsVideoEncoding> ParseVideoEncodingFromHlsMasterPlaylistFileAsync(
            TimeSpan duration,
            FileBase masterFile,
            SwarmAddress? masterSwarmAddress,
            HlsMasterPlaylist masterPlaylist,
            IReadOnlyChunkStore chunkStore)
        {
            ArgumentNullException.ThrowIfNull(masterFile);
            ArgumentNullException.ThrowIfNull(masterPlaylist);

            // Get master playlist directory.
            var masterFileDirectory = GetPlaylistDirectory(masterFile.UUri);

            // Build video variants from streams on master playlist.
            List<HlsVideoVariant> variants = [];
            for (var i = 0; i < masterPlaylist.Streams.Count; i++)
            {
                //a variant of the video has a resolution: a stream without, as one with only the audio, is not a variant
                var stream = masterPlaylist.Streams[i];
                if (stream is not { Height: { } height, Width: { } width })
                    throw new InvalidOperationException(
                        $"The stream {i + 1} of the master playlist declares no resolution: it is not a video variant");

                // Build stream playlist file.
                var streamSwarmAddress = CombinePlaylistAddress(masterSwarmAddress, stream.Uri);
                var streamPlaylistFile = await uFileProvider.BuildFileAsync(
                    CombinePlaylistUri(masterFileDirectory, stream.Uri),
                    streamSwarmAddress,
                    chunkStore).ConfigureAwait(false);
                
                // Parse stream playlist.
                var variant = await ParseVideoVariantFromHlsStreamPlaylistFileAsync(
                    streamPlaylistFile,
                    streamSwarmAddress,
                    height,
                    width,
                    chunkStore).ConfigureAwait(false);
                
                variants.Add(variant);
            }
                        
            return new HlsVideoEncoding(
                duration,
                masterFileDirectory.OriginalUri,
                masterFile,
                variants.ToArray());
        }

        public async Task<HlsVideoVariant> ParseVideoVariantFromHlsStreamPlaylistFileAsync(
            FileBase streamPlaylistFile,
            SwarmAddress? streamPlaylistSwarmAddress,
            int height,
            int width,
            IReadOnlyChunkStore chunkStore)
        {
            ArgumentNullException.ThrowIfNull(streamPlaylistFile);

            // Get stream playlist directory.
            var streamPlaylistDirectory = GetPlaylistDirectory(streamPlaylistFile.UUri);

            // Parse segments.
            var segmentUris = HlsPlaylistParser.ParseMediaPlaylistFileUris(
                await streamPlaylistFile.ReadToStringAsync().ConfigureAwait(false));
            if (segmentUris.Count == 0)
                throw new InvalidOperationException("The stream playlist lists no segment");
            List<FileBase> segmentFiles = [];
            foreach (var segmentUri in segmentUris)
            {
                // Build segment file.
                segmentFiles.Add(await uFileProvider.BuildFileAsync(
                    CombinePlaylistUri(streamPlaylistDirectory, segmentUri),
                    CombinePlaylistAddress(streamPlaylistSwarmAddress, segmentUri),
                    chunkStore).ConfigureAwait(false));
            }

            return new HlsVideoVariant(
                streamPlaylistFile,
                segmentFiles.ToArray(),
                height,
                width);
        }

        public async Task<HlsMasterPlaylist?> TryParseHlsMasterPlaylistFromFileAsync(FileBase hlsPlaylist)
        {
            ArgumentNullException.ThrowIfNull(hlsPlaylist);

            // A master playlist lists its variant streams, which a media playlist can't carry (RFC 8216, 4.3.4).
            return HlsPlaylistParser.TryParseMasterPlaylist(
                await hlsPlaylist.ReadToStringAsync().ConfigureAwait(false),
                out var masterPlaylist) ?
                masterPlaylist :
                null;
        }

        // Helpers.
        // The uris in a playlist are relative to the playlist (RFC 8216, 4.1): a relative one is appended to the
        // directory of the playlist, an absolute one is kept. A playlist that isn't on Swarm has no address, and
        // neither have the files it lists.
        private static SwarmAddress? CombinePlaylistAddress(SwarmAddress? playlistAddress, string uri) =>
            playlistAddress is null ?
                (SwarmAddress?)null : //a bare null would be read as a string, which converts to an address
                SwarmUri.Combine(GetPlaylistDirectory(playlistAddress.Value), uri).ToSwarmAddress();

        private static UUri CombinePlaylistUri(UUri playlistDirectory, string uri) => playlistDirectory switch
        {
            BasicUUri basicDirectory => BasicUUri.Combine(basicDirectory, new BasicUUri(uri)),
            SwarmUUri swarmDirectory => SwarmUUri.Combine(swarmDirectory, new SwarmUUri(uri)),
            _ => throw new InvalidOperationException()
        };

        private static SwarmAddress GetPlaylistDirectory(SwarmAddress playlistAddress) =>
            new(playlistAddress.Reference,
                playlistAddress.Path[..(playlistAddress.Path.LastIndexOf(SwarmAddress.Separator) + 1)]);

        private static UUri GetPlaylistDirectory(UUri playlistUri) => playlistUri switch
        {
            BasicUUri => playlistUri.TryGetParentDirectoryAsAbsoluteUri() ??
                throw new InvalidOperationException($"Can't get parent directory of {playlistUri.OriginalUri}"),
            SwarmUUri => new SwarmUUri(
                GetPlaylistDirectory(SwarmAddress.FromString(playlistUri.ToAbsoluteUri().OriginalUri)),
                UUriKind.OnlineAbsolute),
            _ => throw new InvalidOperationException()
        };
    }
}