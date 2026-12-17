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

using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Etherna.Sdk.Tools.UniversalFiles
{
    public abstract class UFile
    {
        // Fields.
        private (byte[], Encoding?)? onlineResourceCache;

        // Constructor.
        protected UFile(
            UUri fileUri)
        {
            ArgumentNullException.ThrowIfNull(fileUri);
            
            FileUri = fileUri;
        }

        // Properties.
        public UUri FileUri { get; }

        // Methods.
        public void ClearOnlineCache() => onlineResourceCache = null;

        public async Task<bool> ExistsAsync(
            bool useCacheIfOnline = false,
            UUriKind allowedUriKinds = UUriKind.All,
            string? baseDirectory = null,
            CancellationToken cancellationToken = default)
        {
            // Use cache if enabled and available.
            if (useCacheIfOnline && onlineResourceCache != null)
                return true;

            // Get result from handler.
            var absoluteUri = FileUri.ToAbsoluteUri(allowedUriKinds, baseDirectory);
            var (result, resultCache) = await ExistsAsync(absoluteUri, cancellationToken).ConfigureAwait(false);
            
            // Update cache if required.
            if (absoluteUri.UriKind == UUriKind.OnlineAbsolute &&
                resultCache != null &&
                useCacheIfOnline)
                onlineResourceCache = resultCache;

            return result;
        }

        public async Task<long> GetByteSizeAsync(
            bool useCacheIfOnline = false,
            UUriKind allowedUriKinds = UUriKind.All,
            string? baseDirectory = null,
            CancellationToken cancellationToken = default)
        {
            // Use cache if enabled and available.
            if (useCacheIfOnline && onlineResourceCache != null)
                return onlineResourceCache.Value.Item1.LongLength;

            // Get result from handler.
            var absoluteUri = FileUri.ToAbsoluteUri(allowedUriKinds, baseDirectory);
            var (result, resultCache) = await GetByteSizeAsync(absoluteUri, cancellationToken).ConfigureAwait(false);
            
            // Update cache if required.
            if (absoluteUri.UriKind == UUriKind.OnlineAbsolute &&
                resultCache != null &&
                useCacheIfOnline)
                onlineResourceCache = resultCache;

            return result;
        }

        public async Task<(byte[] ByteArray, Encoding? Encoding)> ReadToByteArrayAsync(
            bool useCacheIfOnline = false,
            UUriKind allowedUriKinds = UUriKind.All,
            string? baseDirectory = null,
            CancellationToken cancellationToken = default)
        {
            // Use cache if enabled and available.
            if (useCacheIfOnline && onlineResourceCache != null)
                return onlineResourceCache.Value;

            // Get resource.
            var absoluteUri = FileUri.ToAbsoluteUri(allowedUriKinds, baseDirectory);
            var result = await ReadToByteArrayAsync(absoluteUri, cancellationToken).ConfigureAwait(false);
            
            // Update cache if required.
            if (absoluteUri.UriKind == UUriKind.OnlineAbsolute &&
                useCacheIfOnline)
                onlineResourceCache = result;

            return result;
        }

        public Task<(Stream Stream, Encoding? Encoding)> ReadToStreamAsync(
            UUriKind allowedUriKinds = UUriKind.All,
            string? baseDirectory = null,
            CancellationToken cancellationToken = default)
        {
            // Get resource.
            var absoluteUri = FileUri.ToAbsoluteUri(allowedUriKinds, baseDirectory);
            return ReadToStreamAsync(absoluteUri, cancellationToken);
        }

        public async Task<string> ReadToStringAsync(
            bool useCacheIfOnline = false,
            UUriKind allowedUriKinds = UUriKind.All,
            string? baseDirectory = null,
            CancellationToken cancellationToken = default)
        {
            var (content, encoding) = await ReadToByteArrayAsync(
                useCacheIfOnline,
                allowedUriKinds,
                baseDirectory,
                cancellationToken).ConfigureAwait(false);
            encoding ??= Encoding.UTF8;
            return encoding.GetString(content);
        }

        public Task<string?> TryGetFileNameAsync(
            UUriKind allowedUriKinds = UUriKind.All,
            string? baseDirectory = null,
            CancellationToken cancellationToken = default)
        {
            var absoluteUri = FileUri.ToAbsoluteUri(allowedUriKinds, baseDirectory);
            return TryGetFileNameAsync(absoluteUri, cancellationToken);
        }
        
        // Protected methods.
        protected abstract Task<(bool Result, (byte[] ByteArray, Encoding? Encoding)? ContentCache)> ExistsAsync(
            UUri absoluteUri,
            CancellationToken cancellationToken);
        
        protected abstract Task<(long Result, (byte[] ByteArray, Encoding? Encoding)? ContentCache)> GetByteSizeAsync(
            UUri absoluteUri,
            CancellationToken cancellationToken);
        
        protected abstract Task<(byte[] ByteArray, Encoding? Encoding)> ReadToByteArrayAsync(
            UUri absoluteUri,
            CancellationToken cancellationToken);
        
        protected abstract Task<(Stream Stream, Encoding? Encoding)> ReadToStreamAsync(
            UUri absoluteUri,
            CancellationToken cancellationToken);

        protected abstract Task<string?> TryGetFileNameAsync(
            UUri absoluteUri,
            CancellationToken cancellationToken);
    }
}
