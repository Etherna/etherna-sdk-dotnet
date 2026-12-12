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

using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Etherna.Sdk.Users.Gateway
{
    /// <summary>
    /// An http handler that answers every request with the same status and JSON body, and records the body of
    /// each request it receives.
    /// </summary>
    public sealed class StubHttpMessageHandler(HttpStatusCode statusCode, string? body) : HttpMessageHandler
    {
        // Properties.
        public List<string?> RequestBodies { get; } = [];

        // Protected methods.
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            RequestBodies.Add(request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken));

            var response = new HttpResponseMessage(statusCode) { RequestMessage = request };
            if (body is not null)
                response.Content = new StringContent(body, Encoding.UTF8, "application/json");

            return response;
        }
    }
}
