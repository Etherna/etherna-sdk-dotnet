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
using Etherna.SwarmSdk.Manifest;
using Etherna.SwarmSdk.Models;
using Etherna.SwarmSdk.Stores;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Etherna.Sdk.Tools.Video.Services
{
    public class HlsService(
        IUFileProvider uFileProvider)
        : IHlsService
    {
        // Consts.
        /// <summary>
        /// How many files of a playlist are read at the same time: an online video, or one on Swarm, has thousands of
        /// them, and each one waits for an answer
        /// </summary>
        public const int MaxConcurrentReads = 16;

        // Methods.
        public async Task<HlsAudioVariant> ParseAudioVariantFromHlsStreamPlaylistFileAsync(
            FileBase streamPlaylistFile,
            SwarmAddress? streamPlaylistSwarmAddress,
            HlsMediaPlaylist streamPlaylist,
            string? codecs,
            IReadOnlyChunkStore chunkStore,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(streamPlaylist);
            ArgumentNullException.ThrowIfNull(streamPlaylistFile);

            return new HlsAudioVariant(
                streamPlaylistFile,
                await BuildMediaFilesAsync(
                    streamPlaylistFile,
                    streamPlaylistSwarmAddress,
                    streamPlaylist,
                    chunkStore,
                    cancellationToken).ConfigureAwait(false),
                codecs);
        }

        public async Task<HlsVideoEncoding> ParseVideoEncodingFromHlsMasterPlaylistFileAsync(
            FileBase masterFile,
            SwarmAddress? masterSwarmAddress,
            HlsMasterPlaylist masterPlaylist,
            IReadOnlyDictionary<string, (int Width, int Height)?> streamResolutions,
            IReadOnlyChunkStore chunkStore,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(masterFile);
            ArgumentNullException.ThrowIfNull(masterPlaylist);
            ArgumentNullException.ThrowIfNull(streamResolutions);

            // Get master playlist directory.
            var masterFileDirectory = GetPlaylistDirectory(masterFile.UUri);

            // Read the files of the whole video with one manifest.
            var manifest = await BuildManifestAsync(
                masterSwarmAddress,
                chunkStore,
                cancellationToken).ConfigureAwait(false);

            // Read each playlist of the master playlist once, with the files it lists.
            /* More streams can list the same playlist, as the same video with the audio of each codec, and more
             * playlists the same file, as an i-frame playlist the segments of its variant: who lists them shares them,
             * and they are read once. */
            Dictionary<string, FileBase> mediaFiles = new(StringComparer.Ordinal); //by file key
            Dictionary<string, (FileBase File, HlsMediaPlaylist Playlist, FileBase[] MediaFiles)> playlists =
                new(StringComparer.Ordinal); //by file key
            async Task<(FileBase File, HlsMediaPlaylist Playlist, FileBase[] MediaFiles)> ReadPlaylistAsync(string uri)
            {
                var playlistUri = CombinePlaylistUri(masterFileDirectory, uri);
                var playlistKey = GetFileKey(playlistUri);
                if (playlists.TryGetValue(playlistKey, out var readPlaylist))
                    return readPlaylist;

                var playlistSwarmAddress = CombinePlaylistAddress(masterSwarmAddress, uri);
                var playlistFile = await BuildFileAsync(
                    playlistUri,
                    playlistSwarmAddress,
                    manifest,
                    cancellationToken).ConfigureAwait(false);
                var playlist = await ParseMediaPlaylistAsync(playlistFile, cancellationToken).ConfigureAwait(false);
                readPlaylist = (
                    playlistFile,
                    playlist,
                    await BuildMediaFilesAsync(
                        playlistFile,
                        playlistSwarmAddress,
                        playlist,
                        manifest,
                        mediaFiles,
                        cancellationToken).ConfigureAwait(false));
                playlists.Add(playlistKey, readPlaylist);
                return readPlaylist;
            }

            // Build renditions from renditions on master playlist.
            /* A rendition without uri has its media in the variant streams. A playlist that several groups share, as
             * the same audio for the streams of two codecs, is one rendition. */
            OrderedDictionary<string, HlsRendition> renditions = new(StringComparer.Ordinal); //by playlist uri
            foreach (var rendition in masterPlaylist.Renditions)
            {
                if (rendition.Uri is null || renditions.ContainsKey(rendition.Uri))
                    continue;

                var (playlistFile, _, playlistMediaFiles) = await ReadPlaylistAsync(rendition.Uri).ConfigureAwait(false);
                renditions.Add(rendition.Uri, new HlsRendition(
                    playlistFile,
                    playlistMediaFiles,
                    rendition.Type,
                    rendition.Name,
                    rendition.Language));
            }

            // Build variants from streams on master playlist.
            //the video variants are the same video, whose durations can differ by some frames. The audio can go on
            //after it, and the encoding lasts as its video: with no video, as its longest variant with the audio alone
            var audioDuration = TimeSpan.Zero;
            var videoDuration = TimeSpan.Zero;
            List<HlsAudioVariant> audioVariants = [];
            List<HlsVideoVariant> variants = [];
            for (var i = 0; i < masterPlaylist.Streams.Count; i++)
            {
                var stream = masterPlaylist.Streams[i];

                // Find the resolution of its video.
                /* A stream that declares its resolution is a video variant, and one that tells that it has the audio
                 * alone is not. Of any other, only who reads its media knows what it has. */
                (int Width, int Height)? resolution;
                if (stream is { Height: { } height, Width: { } width })
                    resolution = (width, height);
                else if (stream.IsAudioOnly)
                    resolution = null;
                else if (!streamResolutions.TryGetValue(stream.Uri, out resolution))
                    throw new InvalidOperationException(
                        $"The stream {i + 1} of the master playlist tells neither its resolution nor that it has the audio alone, and the stream resolutions have nothing of it");

                var (playlistFile, playlist, playlistMediaFiles) = await ReadPlaylistAsync(stream.Uri).ConfigureAwait(false);
                if (resolution is null)
                {
                    audioVariants.Add(new HlsAudioVariant(playlistFile, playlistMediaFiles, stream.Codecs));
                    audioDuration = TimeSpan.FromTicks(Math.Max(audioDuration.Ticks, playlist.Duration.Ticks));
                    continue;
                }
                videoDuration = TimeSpan.FromTicks(Math.Max(videoDuration.Ticks, playlist.Duration.Ticks));

                // Find its audio rendition.
                //the ones of its group are alternatives: a player starts from the default one, or from the first when
                //none is. One without a playlist is the audio inside the stream
                var audioGroup = masterPlaylist.Renditions
                    .Where(r => r.Type == HlsRenditionType.Audio && r.GroupId == stream.AudioGroupId)
                    .ToArray();
                var audioRenditionUri = (audioGroup.FirstOrDefault(r => r.IsDefault) ?? audioGroup.FirstOrDefault())?.Uri;

                variants.Add(new HlsVideoVariant(
                    playlistFile,
                    playlistMediaFiles,
                    resolution.Value.Height,
                    resolution.Value.Width,
                    stream.Codecs,
                    audioRenditionUri is null ? null : renditions[audioRenditionUri]));
            }

            // Build i-frame playlists from i-frame streams on master playlist.
            List<HlsIFramePlaylist> iFramePlaylists = [];
            foreach (var iFrameStream in masterPlaylist.IFrameStreams)
            {
                var (playlistFile, _, playlistMediaFiles) = await ReadPlaylistAsync(iFrameStream.Uri).ConfigureAwait(false);
                iFramePlaylists.Add(new HlsIFramePlaylist(playlistFile, playlistMediaFiles));
            }

            return new HlsVideoEncoding(
                variants.Count == 0 ? audioDuration : videoDuration,
                masterFileDirectory.OriginalUri,
                masterFile,
                variants.ToArray(),
                audioVariants.ToArray(),
                renditions.Values.ToArray(),
                iFramePlaylists.ToArray());
        }

        public async Task<HlsVideoVariant> ParseVideoVariantFromHlsStreamPlaylistFileAsync(
            FileBase streamPlaylistFile,
            SwarmAddress? streamPlaylistSwarmAddress,
            HlsMediaPlaylist streamPlaylist,
            int height,
            int width,
            string? codecs,
            HlsRendition? audioRendition,
            IReadOnlyChunkStore chunkStore,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(streamPlaylist);
            ArgumentNullException.ThrowIfNull(streamPlaylistFile);

            return new HlsVideoVariant(
                streamPlaylistFile,
                await BuildMediaFilesAsync(
                    streamPlaylistFile,
                    streamPlaylistSwarmAddress,
                    streamPlaylist,
                    chunkStore,
                    cancellationToken).ConfigureAwait(false),
                height,
                width,
                codecs,
                audioRendition);
        }

        public async Task<HlsMasterPlaylist?> TryParseHlsMasterPlaylistFromFileAsync(
            FileBase hlsPlaylist,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(hlsPlaylist);

            return await TryReadPlaylistTextAsync(hlsPlaylist, cancellationToken).ConfigureAwait(false) is { } text &&
                HlsPlaylistParser.TryParseMasterPlaylist(text, out var masterPlaylist) ?
                masterPlaylist :
                null;
        }

        public async Task<HlsMediaPlaylist?> TryParseHlsMediaPlaylistFromFileAsync(
            FileBase hlsPlaylist,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(hlsPlaylist);

            return await TryReadPlaylistTextAsync(hlsPlaylist, cancellationToken).ConfigureAwait(false) is { } text &&
                HlsPlaylistParser.TryParseMediaPlaylist(text, out var mediaPlaylist) ?
                mediaPlaylist :
                null;
        }

        // Helpers.
        private Task<FileBase> BuildFileAsync(
            UUri uuri,
            SwarmAddress? swarmAddress,
            ReferencedMantarayManifest? manifest,
            CancellationToken cancellationToken) =>
            swarmAddress is null || manifest is null ?
                uFileProvider.BuildFileAsync(uuri, cancellationToken) :
                uFileProvider.BuildFileAsync(uuri, swarmAddress.Value.Path, manifest, cancellationToken);

        /// <summary>
        /// The manifest with the files of a playlist, which are all in the one of the playlist: it keeps the nodes that
        /// it reads, so the files read together ask each one once. Null for a playlist that isn't on Swarm
        /// </summary>
        private static async Task<ReferencedMantarayManifest?> BuildManifestAsync(
            SwarmAddress? playlistSwarmAddress,
            IReadOnlyChunkStore chunkStore,
            CancellationToken cancellationToken) =>
            playlistSwarmAddress is null ?
                null :
                await ReferencedMantarayManifest.BuildNewAsync(
                    playlistSwarmAddress.Value.Reference,
                    chunkStore,
                    cancellationToken: cancellationToken).ConfigureAwait(false);

        /// <summary>
        /// Build the files a media playlist read alone lists, with the manifest of the playlist
        /// </summary>
        private async Task<FileBase[]> BuildMediaFilesAsync(
            FileBase playlistFile,
            SwarmAddress? playlistSwarmAddress,
            HlsMediaPlaylist playlist,
            IReadOnlyChunkStore chunkStore,
            CancellationToken cancellationToken) =>
            await BuildMediaFilesAsync(
                playlistFile,
                playlistSwarmAddress,
                playlist,
                await BuildManifestAsync(
                    playlistSwarmAddress,
                    chunkStore,
                    cancellationToken).ConfigureAwait(false),
                [],
                cancellationToken).ConfigureAwait(false);

        /// <summary>
        /// Build the files a media playlist lists: its media initialization sections and its segments, in its order
        /// </summary>
        /// <param name="readFiles">The files already read, by their key: the playlist takes from there the ones that
        /// another playlist lists too, and adds the ones that it reads</param>
        private async Task<FileBase[]> BuildMediaFilesAsync(
            FileBase playlistFile,
            SwarmAddress? playlistSwarmAddress,
            HlsMediaPlaylist playlist,
            ReferencedMantarayManifest? manifest,
            Dictionary<string, FileBase> readFiles,
            CancellationToken cancellationToken)
        {
            if (playlist.Segments.Count == 0)
                throw new InvalidOperationException("The media playlist lists no segment");

            var playlistDirectory = GetPlaylistDirectory(playlistFile.UUri);
            var listedFiles = playlist.FileUris
                .Select(uri => (
                    Uri: CombinePlaylistUri(playlistDirectory, uri),
                    SwarmAddress: CombinePlaylistAddress(playlistSwarmAddress, uri)))
                .Select(file => (Key: GetFileKey(file.Uri), file.Uri, file.SwarmAddress))
                .DistinctBy(file => file.Key, StringComparer.Ordinal)
                .ToArray();
            var newFiles = listedFiles.Where(file => !readFiles.ContainsKey(file.Key)).ToArray();

            //the first file that can't be read stops the reading of the others
            var files = new FileBase[newFiles.Length];
            await Parallel.ForEachAsync(
                Enumerable.Range(0, newFiles.Length),
                new ParallelOptions
                {
                    CancellationToken = cancellationToken,
                    MaxDegreeOfParallelism = MaxConcurrentReads
                },
                async (i, fileCancellationToken) => files[i] = await BuildFileAsync(
                    newFiles[i].Uri,
                    newFiles[i].SwarmAddress,
                    manifest,
                    fileCancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
            for (var i = 0; i < newFiles.Length; i++)
                readFiles.Add(newFiles[i].Key, files[i]);

            return listedFiles.Select(file => readFiles[file.Key]).ToArray();
        }

        // The uris in a playlist are relative to the playlist (RFC 8216, 4.1): a relative one is appended to the
        // directory of the playlist, an absolute one is kept. A playlist that isn't on Swarm has no address, and
        // neither have the files it lists.
        internal static SwarmAddress? CombinePlaylistAddress(SwarmAddress? playlistAddress, string uri) =>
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

        /// <summary>
        /// The identity of a file, whatever the uri that leads to it: each playlist lists a file from its own
        /// directory, so two of them can list the same one with two uris
        /// </summary>
        private static string GetFileKey(UUri fileUri) =>
            fileUri is not BasicUUri ?
                fileUri.OriginalUri :
                Uri.TryCreate(fileUri.OriginalUri, UriKind.Absolute, out var uri) && !uri.IsFile ?
                    uri.AbsoluteUri :
                    Path.GetFullPath(fileUri.OriginalUri);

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

        private async Task<HlsMediaPlaylist> ParseMediaPlaylistAsync(
            FileBase playlistFile,
            CancellationToken cancellationToken) =>
            await TryParseHlsMediaPlaylistFromFileAsync(playlistFile, cancellationToken).ConfigureAwait(false) ??
            throw new FormatException($"The file {playlistFile.FileName} of the master playlist is not a media playlist");

        private static async Task<string?> TryReadPlaylistTextAsync(FileBase file, CancellationToken cancellationToken)
        {
            var stream = await file.ReadToStreamAsync(cancellationToken).ConfigureAwait(false);
            await using (stream.ConfigureAwait(false))
                return await HlsPlaylistParser.TryReadTextAsync(stream, cancellationToken).ConfigureAwait(false);
        }
    }
}