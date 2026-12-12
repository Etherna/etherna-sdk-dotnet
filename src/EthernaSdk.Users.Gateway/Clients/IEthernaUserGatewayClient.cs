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

using Etherna.Sdk.Gateway.GenClients;
using Etherna.Sdk.Users.Gateway.Models;
using Etherna.SwarmSdk.Models;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Etherna.Sdk.Users.Gateway.Clients
{
    public interface IEthernaUserGatewayClient : IEthernaUserClient
    {
        // Properties.
        /// <summary>
        /// Whether the client is in dry mode: its writes ask nothing to the gateway, and answer as their remarks
        /// say, while its reads ask the gateway as usual.
        /// </summary>
        bool IsDryMode { get; }

        // Methods.
        /// <param name="references">The swarm resource references</param>
        /// <param name="cancellationToken">A cancellation token that can be used by other objects or threads to receive notice of cancellation.</param>
        /// <returns>Whether the download traffic of each resource is funded, by its reference</returns>
        /// <exception cref="EthernaGatewayApiException">A server side error occurred.</exception>
        Task<IDictionary<SwarmReference, bool>> AreResourcesDownloadFundedAsync(
            IEnumerable<SwarmReference> references,
            CancellationToken cancellationToken = default);

        /// <summary>Buy a new postage batch.</summary>
        /// <remarks>
        /// In dry mode no batch is bought: the reference returned gives the zero batch Id to
        /// <see cref="TryGetNewPostageBatchIdFromPostageRefAsync"/>.
        /// </remarks>
        /// <param name="amount">New postage batch amount</param>
        /// <param name="depth">New postage batch depth</param>
        /// <param name="label">New postage batch label</param>
        /// <param name="cancellationToken">A cancellation token that can be used by other objects or threads to receive notice of cancellation.</param>
        /// <returns>A temporary postage batch reference Id</returns>
        /// <exception cref="EthernaGatewayApiException">A server side error occurred.</exception>
        Task<string> BuyPostageBatchAsync(
            BzzValue amount,
            int depth,
            string? label = null,
            CancellationToken cancellationToken = default);

        /// <remarks>In dry mode nothing is defunded, and false is returned.</remarks>
        /// <param name="reference">The swarm resource reference, whole, as it was funded</param>
        /// <param name="cancellationToken">A cancellation token that can be used by other objects or threads to receive notice of cancellation.</param>
        /// <returns>Whether the current user was funding the resource</returns>
        /// <exception cref="EthernaGatewayApiException">A server side error occurred.</exception>
        Task<bool> DefundResourceDownloadAsync(
            SwarmReference reference,
            CancellationToken cancellationToken = default);

        /// <remarks>
        /// The gateway funds a download when the reference the download requests is the funded one: an encrypted
        /// resource is funded by its whole reference, with its key, since its hash alone matches no download.
        /// In dry mode nothing is funded.
        /// </remarks>
        /// <param name="reference">The swarm resource reference, whole, as its downloads request it</param>
        /// <param name="cancellationToken">A cancellation token that can be used by other objects or threads to receive notice of cancellation.</param>
        /// <exception cref="EthernaGatewayApiException">A server side error occurred.</exception>
        Task FundResourceDownloadAsync(
            SwarmReference reference,
            CancellationToken cancellationToken = default);
        
        /// <param name="cancellationToken">A cancellation token that can be used by other objects or threads to receive notice of cancellation.</param>
        /// <exception cref="EthernaGatewayApiException">A server side error occurred.</exception>
        Task<UserCredit> GetCurrentUserCreditAsync(CancellationToken cancellationToken = default);

        /// <param name="cancellationToken">A cancellation token that can be used by other objects or threads to receive notice of cancellation.</param>
        /// <exception cref="EthernaGatewayApiException">A server side error occurred.</exception>
        Task<XDaiValue> GetDownloadBytePriceAsync(CancellationToken cancellationToken = default);

        /// <param name="cancellationToken">A cancellation token that can be used by other objects or threads to receive notice of cancellation.</param>
        /// <returns>The references of the resources whose download traffic the current user funds, as they were funded</returns>
        /// <exception cref="EthernaGatewayApiException">A server side error occurred.</exception>
        Task<IEnumerable<SwarmReference>> GetDownloadFundedResourcesByUserAsync(CancellationToken cancellationToken = default);

        /// <param name="reference">The swarm resource reference</param>
        /// <param name="cancellationToken">A cancellation token that can be used by other objects or threads to receive notice of cancellation.</param>
        /// <exception cref="EthernaGatewayApiException">A server side error occurred.</exception>
        Task<IEnumerable<string>> GetUsersFundingResourceDownloadAsync(
            SwarmReference reference,
            CancellationToken cancellationToken = default);

        /// <param name="cancellationToken">A cancellation token that can be used by other objects or threads to receive notice of cancellation.</param>
        /// <exception cref="EthernaGatewayApiException">A server side error occurred.</exception>
        Task<WelcomePack> GetWelcomePackInfoAsync(CancellationToken cancellationToken = default);

        /// <remarks>In dry mode no welcome pack is required.</remarks>
        /// <param name="cancellationToken">A cancellation token that can be used by other objects or threads to receive notice of cancellation.</param>
        /// <exception cref="EthernaGatewayApiException">A server side error occurred.</exception>
        Task RequireWelcomePackAsync(CancellationToken cancellationToken = default);

        /// <remarks>
        /// In dry mode the reference returned by <see cref="BuyPostageBatchAsync"/> gives the zero batch Id,
        /// without asking the gateway.
        /// </remarks>
        /// <param name="postageReferenceId">Postage batch reference Id</param>
        /// <param name="cancellationToken">A cancellation token that can be used by other objects or threads to receive notice of cancellation.</param>
        /// <returns>New postage batch Id, or null when the gateway has none for the reference: the purchase is still pending, or the reference is unknown</returns>
        /// <exception cref="EthernaGatewayApiException">A server side error occurred, or the gateway gave up the purchase (status 410).</exception>
        Task<PostageBatchId?> TryGetNewPostageBatchIdFromPostageRefAsync(
            string postageReferenceId,
            CancellationToken cancellationToken = default);
    }
}