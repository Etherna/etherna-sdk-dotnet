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
using System.Threading;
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
            IReadOnlyChunkStore chunkStore,
            CancellationToken cancellationToken = default)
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
                    chunkStore,
                    cancellationToken).ConfigureAwait(false);
                
                // Parse stream playlist.
                var variant = await ParseVideoVariantFromHlsStreamPlaylistFileAsync(
                    streamPlaylistFile,
                    streamSwarmAddress,
                    height,
                    width,
                    stream.Codecs,
                    chunkStore,
                    cancellationToken).ConfigureAwait(false);
                
                variants.Add(variant);
            }

            // Build audio renditions from renditions on master playlist.
            /* A rendition without uri has its media in the variant streams. The audio is the only media of a rendition
             * that a video publishes: a rendition with a media of another type would be left out of it. A playlist
             * that several groups share, as the same audio for the streams of two codecs, is one rendition. */
            List<HlsAudioRendition> audioRenditions = [];
            HashSet<string> audioPlaylistUris = new(StringComparer.Ordinal);
            for (var i = 0; i < masterPlaylist.Renditions.Count; i++)
            {
                var rendition = masterPlaylist.Renditions[i];
                if (rendition.Uri is null)
                    continue;
                if (rendition.Type != HlsRenditionType.Audio)
                    throw new InvalidOperationException(
                        $"The rendition {i + 1} of the master playlist has a playlist of type {rendition.Type}: only the audio ones are read");
                if (!audioPlaylistUris.Add(rendition.Uri))
                    continue;

                // Build rendition playlist file, and the files it lists.
                var renditionSwarmAddress = CombinePlaylistAddress(masterSwarmAddress, rendition.Uri);
                var renditionPlaylistFile = await uFileProvider.BuildFileAsync(
                    CombinePlaylistUri(masterFileDirectory, rendition.Uri),
                    renditionSwarmAddress,
                    chunkStore,
                    cancellationToken).ConfigureAwait(false);
                audioRenditions.Add(new HlsAudioRendition(
                    renditionPlaylistFile,
                    await BuildMediaFilesAsync(
                        renditionPlaylistFile,
                        renditionSwarmAddress,
                        chunkStore,
                        cancellationToken).ConfigureAwait(false)));
            }

            return new HlsVideoEncoding(
                duration,
                masterFileDirectory.OriginalUri,
                masterFile,
                variants.ToArray(),
                audioRenditions.ToArray());
        }

        public async Task<HlsVideoVariant> ParseVideoVariantFromHlsStreamPlaylistFileAsync(
            FileBase streamPlaylistFile,
            SwarmAddress? streamPlaylistSwarmAddress,
            int height,
            int width,
            string? codecs,
            IReadOnlyChunkStore chunkStore,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(streamPlaylistFile);

            return new HlsVideoVariant(
                streamPlaylistFile,
                await BuildMediaFilesAsync(
                    streamPlaylistFile,
                    streamPlaylistSwarmAddress,
                    chunkStore,
                    cancellationToken).ConfigureAwait(false),
                height,
                width,
                codecs);
        }

        public async Task<HlsMasterPlaylist?> TryParseHlsMasterPlaylistFromFileAsync(
            FileBase hlsPlaylist,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(hlsPlaylist);

            // A master playlist lists its variant streams, which a media playlist can't carry (RFC 8216, 4.3.4).
            return HlsPlaylistParser.TryParseMasterPlaylist(
                await hlsPlaylist.ReadToStringAsync(cancellationToken).ConfigureAwait(false),
                out var masterPlaylist) ?
                masterPlaylist :
                null;
        }

        // Helpers.
        /// <summary>
        /// Build the files a media playlist lists: its media initialization sections and its segments, in its order
        /// </summary>
        private async Task<FileBase[]> BuildMediaFilesAsync(
            FileBase playlistFile,
            SwarmAddress? playlistSwarmAddress,
            IReadOnlyChunkStore chunkStore,
            CancellationToken cancellationToken)
        {
            var playlistDirectory = GetPlaylistDirectory(playlistFile.UUri);
            var (fileUris, hasSegments) = HlsPlaylistParser.ParseMediaPlaylist(
                await playlistFile.ReadToStringAsync(cancellationToken).ConfigureAwait(false));
            if (!hasSegments)
                throw new InvalidOperationException("The media playlist lists no segment");

            List<FileBase> files = [];
            foreach (var fileUri in fileUris)
                files.Add(await uFileProvider.BuildFileAsync(
                    CombinePlaylistUri(playlistDirectory, fileUri),
                    CombinePlaylistAddress(playlistSwarmAddress, fileUri),
                    chunkStore,
                    cancellationToken).ConfigureAwait(false));
            return files.ToArray();
        }

        // The uris in a playlist are relative to the playlist (RFC 8216, 4.1): a relative one is appended to the
        // directory of the playlist, an absolute one is kept. A playlist that isn't on Swarm has no address, and
        // neither have the files it lists.
        private static SwarmAddress? CombinePlaylistAddress(SwarmAddress? playlistAddress, string uri) =>
            playlistAddress is null ?
                (SwarmAddress?)null : //a bare null would be read as a string, which converts to an address
                CombineSwarmPlaylistUri(GetPlaylistDirectory(playlistAddress.Value), uri);

        private static UUri CombinePlaylistUri(UUri playlistDirectory, string uri) => playlistDirectory switch
        {
            BasicUUri basicDirectory => BasicUUri.Combine(basicDirectory, uri),
            SwarmUUri => new SwarmUUri(
                CombineSwarmPlaylistUri(SwarmAddress.FromString(playlistDirectory.OriginalUri), uri),
                UUriKind.OnlineAbsolute),
            _ => throw new InvalidOperationException()
        };

        // A player resolves the uris of a playlist as uri references (RFC 3986, 5.2), and a Swarm address has no
        // scheme: on Swarm, a uri with a reference as first segment is a relative path too, appended to the directory
        // of the playlist in its manifest, and not the address of another manifest. A uri with a scheme leads a player
        // out of the manifest, to another host, and a rooted one (a "//host" one too) to the root of the host, above
        // the path of the manifest on a gateway ("/bzz/<reference>/"): there the files of the video are not on Swarm.
        private static SwarmAddress CombineSwarmPlaylistUri(SwarmAddress playlistDirectory, string uri)
        {
            var schemeEnd = uri.IndexOf(':', StringComparison.Ordinal);
            if (schemeEnd > 0 && Uri.CheckSchemeName(uri[..schemeEnd]))
                throw new InvalidOperationException(
                    $"The playlist in {playlistDirectory} on Swarm lists a uri of scheme {uri[..schemeEnd]}, out of its manifest");
            if (uri is ['/', ..])
                throw new InvalidOperationException(
                    $"The playlist in {playlistDirectory} on Swarm lists a rooted uri, out of its manifest on a gateway");

            return SwarmUri.Combine(playlistDirectory, new SwarmUri(uri, UriKind.Relative)).ToSwarmAddress();
        }

        private static SwarmAddress GetPlaylistDirectory(SwarmAddress playlistAddress) =>
            new(playlistAddress.Reference,
                playlistAddress.Path[..(playlistAddress.Path.AsSpan().LastIndexOf(SwarmAddress.Separator) + 1)]);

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