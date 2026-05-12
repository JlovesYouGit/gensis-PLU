using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace GenesisPuller
{
    public class GPUCopyToken
    {
        public string TokenId { get; set; }
        public string SourceObjectId { get; set; }
        public string GPUId { get; set; }
        public byte[] TokenData { get; set; }
        public string Signature { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime ExpiresAt { get; set; }
        public bool IsTotalityInternal { get; set; }
        public string InternalKey { get; set; }
        public long SizeBytes { get; set; }
        public bool IsValid => DateTime.UtcNow < ExpiresAt;
    }

    public class PullableObject
    {
        public string ObjectId { get; set; }
        public string ObjectType { get; set; }
        public byte[] ObjectData { get; set; }
        public string SourceAddress { get; set; }
        public DateTime CreatedAt { get; set; }
        public bool IsPulled { get; set; }
        public string GPUBufferId { get; set; }
        public Dictionary<string, object> Metadata { get; set; }
    }

    public class TotalityInternal
    {
        public string InternalId { get; set; }
        public byte[] InternalData { get; set; }
        string InternalSignature { get; set; }
        public DateTime InternalTimestamp { get; set; }
        public bool IsSealed { get; set; }
        public string SealingKey { get; set; }
    }

    public class ObjectPuller
    {
        private readonly GPUResourceManager _gpuManager;
        private readonly ConcurrentDictionary<string, PullableObject> _pullableObjects;
        private readonly ConcurrentDictionary<string, GPUCopyToken> _copyTokens;
        private readonly ConcurrentDictionary<string, TotalityInternal> _totalityInternals;
        private readonly string _masterKey;

        public ObjectPuller(GPUResourceManager gpuManager)
        {
            _gpuManager = gpuManager;
            _pullableObjects = new ConcurrentDictionary<string, PullableObject>();
            _copyTokens = new ConcurrentDictionary<string, GPUCopyToken>();
            _totalityInternals = new ConcurrentDictionary<string, TotalityInternal>();
            _masterKey = GenerateMasterKey();
        }

        private string GenerateMasterKey()
        {
            using (var rng = RandomNumberGenerator.Create())
            {
                var keyBytes = new byte[32];
                rng.GetBytes(keyBytes);
                return Convert.ToBase64String(keyBytes);
            }
        }

        public async Task<string> CreatePullableObject(byte[] data, string objectType, string sourceAddress)
        {
            var obj = new PullableObject
            {
                ObjectId = Guid.NewGuid().ToString(),
                ObjectType = objectType,
                ObjectData = data,
                SourceAddress = sourceAddress,
                CreatedAt = DateTime.UtcNow,
                IsPulled = false,
                Metadata = new Dictionary<string, object>()
            };

            // Store object in GPU buffer
            var bufferId = await _gpuManager.AllocateBuffer(data);
            obj.GPUBufferId = bufferId;

            _pullableObjects[obj.ObjectId] = obj;
            return obj.ObjectId;
        }

        public async Task<GPUCopyToken> GenerateCopyToken(string objectId, string gpuId, bool totalityInternal = false)
        {
            if (!_pullableObjects.TryGetValue(objectId, out var obj))
            {
                throw new ArgumentException($"Object {objectId} not found");
            }

            var tokenId = Guid.NewGuid().ToString();
            var tokenData = CreateTokenData(obj, tokenId);
            var signature = SignTokenData(tokenData);

            var token = new GPUCopyToken
            {
                TokenId = tokenId,
                SourceObjectId = objectId,
                GPUId = gpuId,
                TokenData = tokenData,
                Signature = signature,
                CreatedAt = DateTime.UtcNow,
                ExpiresAt = DateTime.UtcNow.AddHours(1),
                IsTotalityInternal = totalityInternal,
                InternalKey = totalityInternal ? GenerateInternalKey() : null,
                SizeBytes = obj.ObjectData.Length
            };

            // Create totality internal if requested
            if (totalityInternal)
            {
                await CreateTotalityInternal(obj, token);
            }

            _copyTokens[tokenId] = token;
            return token;
        }

        private byte[] CreateTokenData(PullableObject obj, string tokenId)
        {
            var tokenInfo = new
            {
                TokenId = tokenId,
                ObjectId = obj.ObjectId,
                GPUId = obj.GPUBufferId,
                Timestamp = DateTime.UtcNow,
                Size = obj.ObjectData.Length,
                Source = obj.SourceAddress
            };

            return Encoding.UTF8.GetBytes(JsonSerializer.Serialize(tokenInfo));
        }

        private string SignTokenData(byte[] tokenData)
        {
            using (var sha256 = SHA256.Create())
            {
                var hash = sha256.ComputeHash(tokenData);
                var keyBytes = Convert.FromBase64String(_masterKey);
                var combined = new byte[hash.Length + keyBytes.Length];
                Buffer.BlockCopy(hash, 0, combined, 0, hash.Length);
                Buffer.BlockCopy(keyBytes, 0, combined, hash.Length, keyBytes.Length);
                
                var finalHash = sha256.ComputeHash(combined);
                return Convert.ToBase64String(finalHash);
            }
        }

        private string GenerateInternalKey()
        {
            using (var rng = RandomNumberGenerator.Create())
            {
                var keyBytes = new byte[24];
                rng.GetBytes(keyBytes);
                return Convert.ToBase64String(keyBytes);
            }
        }

        private async Task CreateTotalityInternal(PullableObject obj, GPUCopyToken token)
        {
            var internalId = Guid.NewGuid().ToString();
            var internalData = CreateInternalData(obj, token);
            var internalSignature = SignInternalData(internalData);

            var totality = new TotalityInternal
            {
                InternalId = internalId,
                InternalData = internalData,
                InternalSignature = internalSignature,
                InternalTimestamp = DateTime.UtcNow,
                IsSealed = true,
                SealingKey = token.InternalKey
            };

            _totalityInternals[internalId] = totality;

            // Store totality internal in protected GPU buffer
            await _gpuManager.CreateEngravedBuffer(
                internalData, 
                token.InternalKey, 
                $"TOTALITY_{internalId}"
            );
        }

        private byte[] CreateInternalData(PullableObject obj, GPUCopyToken token)
        {
            var internalInfo = new
            {
                ObjectId = obj.ObjectId,
                TokenId = token.TokenId,
                GPUId = token.GPUId,
                MasterKeyHash = _masterKey.Substring(0, 16),
                InternalTimestamp = DateTime.UtcNow,
                ObjectType = obj.ObjectType,
                SourceAddress = obj.SourceAddress,
                IsTotality = true
            };

            return Encoding.UTF8.GetBytes(JsonSerializer.Serialize(internalInfo));
        }

        private string SignInternalData(byte[] internalData)
        {
            using (var sha256 = SHA256.Create())
            {
                var hash = sha256.ComputeHash(internalData);
                return Convert.ToBase64String(hash);
            }
        }

        public async Task<bool> ValidateCopyToken(string tokenId)
        {
            if (!_copyTokens.TryGetValue(tokenId, out var token))
            {
                return false;
            }

            if (!token.IsValid)
            {
                return false;
            }

            // Verify signature
            var expectedSignature = SignTokenData(token.TokenData);
            return token.Signature == expectedSignature;
        }

        public async Task<byte[]> PullFromToken(string tokenId, string internalKey = null)
        {
            if (!await ValidateCopyToken(tokenId))
            {
                throw new UnauthorizedAccessException("Invalid or expired token");
            }

            if (!_copyTokens.TryGetValue(tokenId, out var token))
            {
                throw new ArgumentException("Token not found");
            }

            if (token.IsTotalityInternal)
            {
                if (string.IsNullOrEmpty(internalKey))
                {
                    throw new UnauthorizedAccessException("Internal key required for totality internal objects");
                }

                return await ExtractTotalityInternal(token, internalKey);
            }

            // Regular object pull
            if (_pullableObjects.TryGetValue(token.SourceObjectId, out var obj))
            {
                return await _gpuManager.RetrieveBuffer(obj.GPUBufferId);
            }

            return null;
        }

        private async Task<byte[]> ExtractTotalityInternal(GPUCopyToken token, string internalKey)
        {
            // Find the totality internal for this token
            foreach (var totality in _totalityInternals.Values)
            {
                if (totality.SealingKey == token.InternalKey)
                {
                    // Extract from protected GPU buffer
                    var protectedBuffers = await _gpuManager.GetProtectedBuffers();
                    var targetBuffer = protectedBuffers.Find(b => 
                        b.ProtectionKey?.Contains($"TOTALITY_") == true
                    );

                    if (targetBuffer != null)
                    {
                        return await _gpuManager.ExtractEngravedData(
                            targetBuffer.BufferId,
                            internalKey,
                            $"TOTALITY_{totality.InternalId}"
                        );
                    }
                }
            }

            throw new UnauthorizedAccessException("Invalid internal key or totality not found");
        }

        public async Task<bool> SealTotalityInternal(string internalId)
        {
            if (_totalityInternals.TryGetValue(internalId, out var totality))
            {
                totality.IsSealed = true;
                return true;
            }
            return false;
        }

        public PullableObject GetPullableObject(string objectId)
        {
            return _pullableObjects.TryGetValue(objectId, out var obj) ? obj : null;
        }

        public GPUCopyToken GetCopyToken(string tokenId)
        {
            return _copyTokens.TryGetValue(tokenId, out var token) ? token : null;
        }

        public TotalityInternal GetTotalityInternal(string internalId)
        {
            return _totalityInternals.TryGetValue(internalId, out var totality) ? totality : null;
        }

        public async Task CleanupExpiredTokens()
        {
            var expiredTokens = new List<string>();
            
            foreach (var token in _copyTokens.Values)
            {
                if (!token.IsValid)
                {
                    expiredTokens.Add(token.TokenId);
                }
            }

            foreach (var tokenId in expiredTokens)
            {
                _copyTokens.TryRemove(tokenId, out _);
            }
        }

        public void Dispose()
        {
            _pullableObjects.Clear();
            _copyTokens.Clear();
            _totalityInternals.Clear();
        }
    }
}
