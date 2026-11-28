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
using Etherna.SwarmSdk.Manifest;
using Etherna.SwarmSdk.Models;
using Etherna.SwarmSdk.Stores;
using M3U8Parser;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Etherna.Sdk.Tools.Video.Services
{
    public class HlsService(
        IUFileProvider uFileProvider)
        : IHlsService
    {
        // Consts.
        private const string MasterPlaylistStreamTag = "#EXT-X-STREAM-INF";

        public async Task<HlsVideoEncoding> ParseVideoEncodingFromHlsMasterPlaylistFileAsync(
            TimeSpan duration,
            FileBase masterFile,
            SwarmAddress? masterSwarmAddress,
            MasterPlaylist masterPlaylist,
            IReadOnlyChunkStore chunkStore)
        {
            ArgumentNullException.ThrowIfNull(masterFile);
            ArgumentNullException.ThrowIfNull(masterPlaylist);

            // Get master playlist directory.
            var masterFileDirectory = GetPlaylistDirectory(masterFile.UUri);

            // Build video variants from streams on master playlist.
            List<HlsVideoVariant> variants = [];
            foreach (var streamInfo in masterPlaylist.Streams)
            {
                // Build stream playlist file.
                var streamPlaylistFile = await FileBase.BuildFromUFileAsync(
                    uFileProvider.BuildNewUFile(CombinePlaylistUri(masterFileDirectory, streamInfo.Uri)))
                    .ConfigureAwait(false);
                SwarmAddress? streamSwarmAddress = null;
                if (masterSwarmAddress is not null)
                {
                    streamSwarmAddress = CombinePlaylistAddress(masterSwarmAddress.Value, streamInfo.Uri);
                    streamPlaylistFile.SwarmReference = await SwarmAddressResolver.ResolveReferenceAsync(
                        streamSwarmAddress.Value,
                        chunkStore).ConfigureAwait(false);
                }
                
                // Parse stream playlist.
                var variant = await ParseVideoVariantFromHlsStreamPlaylistFileAsync(
                    streamPlaylistFile,
                    streamSwarmAddress,
                    (int)streamInfo.Resolution.Height,
                    (int)streamInfo.Resolution.Width,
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
            var streamPlaylist =
                MediaPlaylist.LoadFromText(await streamPlaylistFile.ReadToStringAsync().ConfigureAwait(false));
            List<FileBase> segmentFiles = [];
            foreach (var segment in streamPlaylist.MediaSegments.First().Segments)
            {
                // Build segment file.
                var segmentFile = await FileBase.BuildFromUFileAsync(
                    uFileProvider.BuildNewUFile(CombinePlaylistUri(streamPlaylistDirectory, segment.Uri)))
                    .ConfigureAwait(false);
                if (streamPlaylistSwarmAddress is not null)
                {
                    var segmentSwarmAddress = CombinePlaylistAddress(streamPlaylistSwarmAddress.Value, segment.Uri);
                    segmentFile.SwarmReference = await SwarmAddressResolver.ResolveReferenceAsync(
                            segmentSwarmAddress,
                            chunkStore).ConfigureAwait(false);
                }

                segmentFiles.Add(segmentFile);
            }

            return new HlsVideoVariant(
                streamPlaylistFile,
                segmentFiles.ToArray(),
                height,
                width);
        }

        public async Task<MasterPlaylist?> TryParseHlsMasterPlaylistFromFileAsync(FileBase hlsPlaylist)
        {
            ArgumentNullException.ThrowIfNull(hlsPlaylist);
            
            var hlsPlaylistText = await hlsPlaylist.ReadToStringAsync().ConfigureAwait(false);
            
            // A master playlist lists its variant streams with EXT-X-STREAM-INF tags, which a media playlist can't carry
            // (RFC 8216, 4.3.4). The parser can't tell them apart: it reads either kind as the other without failing.
            var isMasterPlaylist = hlsPlaylistText
                .Split('\n')
                .Any(line => line.TrimStart().StartsWith(MasterPlaylistStreamTag, StringComparison.Ordinal));

            return isMasterPlaylist ? MasterPlaylist.LoadFromText(hlsPlaylistText) : null;
        }

        // Helpers.
        // The uris in a playlist are relative to the playlist (RFC 8216, 4.1): a relative one is appended to the
        // directory of the playlist, an absolute one is kept.
        private static SwarmAddress CombinePlaylistAddress(SwarmAddress playlistAddress, string uri) =>
            SwarmUri.Combine(GetPlaylistDirectory(playlistAddress), uri).ToSwarmAddress();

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