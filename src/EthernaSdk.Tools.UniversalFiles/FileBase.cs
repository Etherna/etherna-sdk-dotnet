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

using Etherna.SwarmSdk.Models;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Etherna.Sdk.Tools.UniversalFiles
{
    public class FileBase(
        long byteSize,
        string fileName,
        UFile universalFile,
        SwarmReference? swarmReference)
    {
        // Static builders.
        public static async Task<FileBase> BuildFromUFileAsync(
            UFile uFile,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(uFile);
            
            var fileSize = await uFile.GetByteSizeAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
            var fileName = await uFile.TryGetFileNameAsync(cancellationToken: cancellationToken).ConfigureAwait(false) ??
                throw new InvalidOperationException($"Can't get file name from {uFile.FileUri.OriginalUri}");
            
            return new FileBase(fileSize, fileName,uFile, null);
        }
        
        // Properties.
        public long ByteSize { get; } = byteSize;
        public string FileName { get; } = fileName;
        public SwarmReference? SwarmReference { get; set; } = swarmReference;
        public UUri UUri => universalFile.FileUri;
        
        // Methods.
        public async Task<Stream> ReadToStreamAsync(CancellationToken cancellationToken = default) =>
            (await universalFile.ReadToStreamAsync(cancellationToken: cancellationToken).ConfigureAwait(false)).Stream;

        public Task<string> ReadToStringAsync(CancellationToken cancellationToken = default) =>
            universalFile.ReadToStringAsync(cancellationToken: cancellationToken);
    }
}
