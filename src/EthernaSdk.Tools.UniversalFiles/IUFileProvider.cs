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
using System.Threading;
using System.Threading.Tasks;

namespace Etherna.Sdk.Tools.UniversalFiles
{
    public interface IUFileProvider
    {
        BasicUFile BuildNewUFile(BasicUUri uuri);

        UFile BuildNewUFile(UUri uuri);

        /// <summary>
        /// Get a file as a local one. A file that is already local is returned as it is, any other is copied. The copy is at
        /// its path only when it is complete: until then it has another name beside it, and a file that was already there
        /// stays as it was, also when the copy fails
        /// </summary>
        /// <param name="inputUFile">The file</param>
        /// <param name="allowedUriKinds">Optional restrictions for the uri kind of the file</param>
        /// <param name="baseDirectory">Optional base directory, required for an online relative uri</param>
        /// <param name="outputUUri">The local absolute uri of the copy. When it is null, the copy is named after the file, in
        /// a temporary directory of its own</param>
        /// <param name="progress">Takes the bytes copied until then, each time that some are</param>
        /// <param name="cancellationToken">The cancellation token</param>
        /// <returns>The local file</returns>
        Task<BasicUFile> ToLocalUFileAsync(
            UFile inputUFile,
            UUriKind allowedUriKinds = UUriKind.All,
            string? baseDirectory = null,
            BasicUUri? outputUUri = null,
            IProgress<long>? progress = null,
            CancellationToken cancellationToken = default);
    }
}