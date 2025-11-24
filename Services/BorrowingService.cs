using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Google.Cloud.Firestore;
using NoSQlICTinventory.Models;

namespace NoSQlICTinventory.Services;

public class BorrowingService
{
    private readonly FirestoreDb? _db;
    private readonly bool _useInMemory;
    private const string CollectionName = "borrowRequests";
    private static readonly ConcurrentDictionary<string, BorrowRequest> InMemoryRequests = new();

    public BorrowingService(FirestoreDb? db = null, ServiceModeOptions? options = null)
    {
        _db = db;
        _useInMemory = db is null || (options?.UseMockData ?? false);
    }

    public async Task<string> CreateRequestAsync(string productId, string productName, string userId, string userEmail, string? reason = null)
    {
        var request = new BorrowRequest
        {
            Id = Guid.NewGuid().ToString(),
            ProductId = productId,
            ProductName = productName,
            UserId = userId,
            UserEmail = userEmail,
            Status = "pending",
            Reason = reason,
            RequestedAt = Timestamp.GetCurrentTimestamp()
        };

        if (_useInMemory)
        {
            InMemoryRequests[request.Id] = request;
            return await Task.FromResult(request.Id);
        }

        DocumentReference doc = _db!.Collection(CollectionName).Document();
        request.Id = doc.Id;
        await doc.SetAsync(request);
        return doc.Id;
    }

    public async Task<BorrowRequest?> GetByIdAsync(string id)
    {
        if (_useInMemory)
        {
            InMemoryRequests.TryGetValue(id, out var request);
            return await Task.FromResult(request);
        }

        DocumentSnapshot snap = await _db!.Collection(CollectionName).Document(id).GetSnapshotAsync();
        return snap.Exists ? snap.ConvertTo<BorrowRequest>() : null;
    }

    public async Task<IReadOnlyList<BorrowRequest>> GetAllAsync()
    {
        if (_useInMemory)
        {
            return await Task.FromResult(InMemoryRequests.Values.ToList());
        }

        QuerySnapshot snapshot = await _db!.Collection(CollectionName).GetSnapshotAsync();
        return snapshot.Documents.Select(d => d.ConvertTo<BorrowRequest>()).ToList();
    }

    public async Task<IReadOnlyList<BorrowRequest>> GetPendingAsync()
    {
        if (_useInMemory)
        {
            return await Task.FromResult(InMemoryRequests.Values
                .Where(r => r.Status == "pending")
                .ToList());
        }

        QuerySnapshot snapshot = await _db!.Collection(CollectionName)
            .WhereEqualTo("Status", "pending")
            .GetSnapshotAsync();
        return snapshot.Documents.Select(d => d.ConvertTo<BorrowRequest>()).ToList();
    }

    public async Task<IReadOnlyList<BorrowRequest>> GetByUserIdAsync(string userId)
    {
        if (_useInMemory)
        {
            return await Task.FromResult(InMemoryRequests.Values
                .Where(r => r.UserId == userId)
                .ToList());
        }

        QuerySnapshot snapshot = await _db!.Collection(CollectionName)
            .WhereEqualTo("UserId", userId)
            .GetSnapshotAsync();
        return snapshot.Documents.Select(d => d.ConvertTo<BorrowRequest>()).ToList();
    }

    public async Task ApproveAsync(string requestId, string processedBy)
    {
        if (_useInMemory)
        {
            if (InMemoryRequests.TryGetValue(requestId, out var request))
            {
                request.Status = "approved";
                request.ProcessedAt = Timestamp.GetCurrentTimestamp();
                request.ProcessedBy = processedBy;
                InMemoryRequests[requestId] = request;
            }
            return;
        }

        await _db!.Collection(CollectionName).Document(requestId).UpdateAsync(new Dictionary<string, object>
        {
            { "Status", "approved" },
            { "ProcessedAt", Timestamp.GetCurrentTimestamp() },
            { "ProcessedBy", processedBy }
        });
    }

    public async Task RejectAsync(string requestId, string processedBy, string? rejectionReason = null)
    {
        if (_useInMemory)
        {
            if (InMemoryRequests.TryGetValue(requestId, out var request))
            {
                request.Status = "rejected";
                request.ProcessedAt = Timestamp.GetCurrentTimestamp();
                request.ProcessedBy = processedBy;
                request.RejectionReason = rejectionReason;
                InMemoryRequests[requestId] = request;
            }
            return;
        }

        var updates = new Dictionary<string, object>
        {
            { "Status", "rejected" },
            { "ProcessedAt", Timestamp.GetCurrentTimestamp() },
            { "ProcessedBy", processedBy }
        };

        if (!string.IsNullOrEmpty(rejectionReason))
        {
            updates["RejectionReason"] = rejectionReason;
        }

        await _db!.Collection(CollectionName).Document(requestId).UpdateAsync(updates);
    }
}

