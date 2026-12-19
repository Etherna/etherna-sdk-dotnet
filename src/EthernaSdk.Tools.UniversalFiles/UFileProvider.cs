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

using Etherna.Sdk.Tools.UniversalFiles.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace Etherna.Sdk.Tools.UniversalFiles
{
    public class UFileProvider : IUFileProvider
    {
        // Consts.
        private const int CopyBufferSize = 80 * 1024;
        internal const string PartialFileExtension = ".ufile-partial"; //of no other program, whose files are not overwritten

        // Fields.
        private readonly Dictionary<Type, Func<UUri, UFile>> uFileBuilders = new(); //<typeof(UUri), UFile builder>

        // Constructor.
        public UFileProvider(
            IHttpClientFactory httpClientFactory,
            ILogger<UFileProvider>? logger = null)
        {
            Logger = logger ?? NullLogger<UFileProvider>.Instance;
            uFileBuilders[typeof(BasicUUri)] = uuri => new BasicUFile((BasicUUri)uuri, httpClientFactory, Logger);
        }

        // Properties.
        /// <summary>
        /// The logger of the provider, shared with the files it builds
        /// </summary>
        internal ILogger Logger { get; }
        
        // Methods.
        public BasicUFile BuildNewUFile(BasicUUri uuri) =>
            (BasicUFile)BuildNewUFile((UUri)uuri);
        
        public UFile BuildNewUFile(UUri uuri)
        {
            ArgumentNullException.ThrowIfNull(uuri);
            
            var builder = uFileBuilders[uuri.GetType()];
            return builder(uuri);
        }
        
        public void RegisterUUriType<TUUri>(Func<TUUri, UFile> builder) where TUUri : UUri =>
            uFileBuilders[typeof(TUUri)] = uuri => builder((TUUri)uuri);

        public async Task<BasicUFile> ToLocalUFileAsync(
            UFile inputUFile,
            UUriKind allowedUriKinds = UUriKind.All,
            string? baseDirectory = null,
            BasicUUri? outputUUri = null,
            IProgress<long>? progress = null,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(inputUFile);

            // If it's already a local file, skip file retrieve.
            if (inputUFile is BasicUFile basicUFile &&
                (basicUFile.FileUri.UriKind & allowedUriKinds & UUriKind.Local) != 0)
                return basicUFile;
            
            if (outputUUri != null && outputUUri.UriKind != UUriKind.LocalAbsolute)
                throw new InvalidOperationException("If provided, output uuri must be local and absolute");

            // The file is opened before anything is written, so that a failed read leaves nothing behind.
            var inputFileStream = (await inputUFile.ReadToStreamAsync(
                allowedUriKinds,
                baseDirectory,
                cancellationToken).ConfigureAwait(false)).Stream;
            await using (inputFileStream.ConfigureAwait(false))
            {
                DirectoryInfo? tmpDirectory = null;
                if (outputUUri is null)
                {
                    // The copy is named after the file, in a directory of its own. The name comes from whoever
                    // published the file, as the metadata of a Swarm file: the characters this system refuses in a
                    // file name are replaced, and so is a name that would be the directory itself.
                    var fileName = await inputUFile.TryGetFileNameAsync(
                        allowedUriKinds,
                        baseDirectory,
                        cancellationToken).ConfigureAwait(false);
                    if (fileName is not null)
                        fileName = string.Join('_', fileName.Split(Path.GetInvalidFileNameChars()));
                    if (fileName is null or "" or "." or "..")
                        fileName = Path.GetRandomFileName();
                    tmpDirectory = Directory.CreateDirectory(Path.Join(Path.GetTempPath(), Guid.NewGuid().ToString()));
                    outputUUri = new BasicUUri(Path.Join(tmpDirectory.FullName, fileName), UUriKind.LocalAbsolute);
                }

                // The copy takes its name in one move, once it is complete: a process that ends halfway never leaves a
                // part of the file with the name of the whole one, and a file that was there is replaced only then.
                // The name of a partial copy is always the same, so the next copy writes over the one left behind.
                var outputFilePath = outputUUri.ToAbsoluteUri().OriginalUri;
                var partialFilePath = tmpDirectory is null ?
                    outputFilePath + PartialFileExtension :
                    Path.Join(tmpDirectory.FullName, PartialFileExtension); //the name of the file can have no place for it
                var outputFileStream = new FileStream(
                    partialFilePath,
                    FileMode.Create,
                    FileAccess.Write,
                    FileShare.None,
                    bufferSize: 0); //the copy has its own
                try
                {
                    await using (outputFileStream.ConfigureAwait(false))
                    {
                        var buffer = new byte[CopyBufferSize];
                        var copiedByteSize = 0L;
                        int readByteSize;
                        while ((readByteSize = await inputFileStream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) != 0)
                        {
                            await outputFileStream.WriteAsync(
                                buffer.AsMemory(0, readByteSize),
                                cancellationToken).ConfigureAwait(false);
                            copiedByteSize += readByteSize;
                            progress?.Report(copiedByteSize);
                        }

                        //a power cut can leave the new name on the disk, and not the content that is still in memory
                        RandomAccess.FlushToDisk(outputFileStream.SafeFileHandle);
                    }
                    File.Move(partialFilePath, outputFilePath, true);
                }
                catch
                {
                    // A copy that fails, or is canceled, leaves nothing behind: neither the partial file, nor the
                    // temporary directory made for it.
                    File.Delete(partialFilePath);
                    tmpDirectory?.Delete();
                    throw;
                }
                Logger.UFileCopiedToLocalFile(inputUFile.FileUri.OriginalUri, outputFilePath);
            }

            return BuildNewUFile(outputUUri);
        }
    }
}