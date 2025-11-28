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

    public async Task<string> CreateRequestAsync(string productId, string productName, string userId, string userEmail, string? reason = null, DateTime? fromDate = null, DateTime? toDate = null)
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

        if (fromDate.HasValue)
        {
            request.FromDate = Timestamp.FromDateTime(fromDate.Value.ToUniversalTime());
        }

        if (toDate.HasValue)
        {
            request.ToDate = Timestamp.FromDateTime(toDate.Value.ToUniversalTime());
        }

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

    public async Task ApproveAsync(string requestId, string processedBy, string? qrCodeUrl = null)
    {
        if (_useInMemory)
        {
            if (InMemoryRequests.TryGetValue(requestId, out var request))
            {
                request.Status = "approved";
                request.ProcessedAt = Timestamp.GetCurrentTimestamp();
                request.ProcessedBy = processedBy;
                request.BorrowDate = request.FromDate ?? Timestamp.GetCurrentTimestamp();
                request.DueDate = request.ToDate ?? request.FromDate ?? Timestamp.GetCurrentTimestamp();
                if (!string.IsNullOrEmpty(qrCodeUrl)) request.QrCodeUrl = qrCodeUrl;
                InMemoryRequests[requestId] = request;
            }
            await Task.CompletedTask;
            return;
        }

        // Get the request to access FromDate and ToDate
        var borrowRequest = await GetByIdAsync(requestId);
        if (borrowRequest == null) return;

        var updates = new Dictionary<string, object>
        {
            { "Status", "approved" },
            { "ProcessedAt", Timestamp.GetCurrentTimestamp() },
            { "ProcessedBy", processedBy },
            { "BorrowDate", borrowRequest.FromDate ?? Timestamp.GetCurrentTimestamp() },
            { "DueDate", borrowRequest.ToDate ?? borrowRequest.FromDate ?? Timestamp.GetCurrentTimestamp() }
        };

        if (!string.IsNullOrEmpty(qrCodeUrl)) updates["QrCodeUrl"] = qrCodeUrl;

        await _db!.Collection(CollectionName).Document(requestId).UpdateAsync(updates);
    }

    public async Task<IReadOnlyList<BorrowRequest>> GetApprovedAsync()
    {
        if (_useInMemory)
        {
            return await Task.FromResult(InMemoryRequests.Values
                .Where(r => r.Status == "approved")
                .ToList());
        }

        QuerySnapshot snapshot = await _db!.Collection(CollectionName)
            .WhereEqualTo("Status", "approved")
            .GetSnapshotAsync();
        return snapshot.Documents.Select(d => d.ConvertTo<BorrowRequest>()).ToList();
    }

    public async Task RequestReturnAsync(string requestId)
    {
        if (_useInMemory)
        {
            if (InMemoryRequests.TryGetValue(requestId, out var request))
            {
                request.Status = "return_requested";
                InMemoryRequests[requestId] = request;
            }
            return;
        }

        await _db!.Collection(CollectionName).Document(requestId).UpdateAsync(new Dictionary<string, object>
        {
            { "Status", "return_requested" }
        });
    }

    public async Task ProcessReturnAsync(string requestId, string processedBy)
    {
        if (_useInMemory)
        {
            if (InMemoryRequests.TryGetValue(requestId, out var request))
            {
                request.Status = "returned";
                request.ReturnDate = Timestamp.GetCurrentTimestamp();
                request.ProcessedBy = processedBy;
                InMemoryRequests[requestId] = request;
            }
            return;
        }

        await _db!.Collection(CollectionName).Document(requestId).UpdateAsync(new Dictionary<string, object>
        {
            { "Status", "returned" },
            { "ReturnDate", Timestamp.GetCurrentTimestamp() },
            { "ProcessedBy", processedBy }
        });
    }

    public async Task MarkAsReturnedAsync(string requestId, Timestamp returnDate)
    {
        if (_useInMemory)
        {
            if (InMemoryRequests.TryGetValue(requestId, out var request))
            {
                request.Status = "returned";
                request.ReturnDate = returnDate;
                InMemoryRequests[requestId] = request;
            }
            return;
        }

        await _db!.Collection(CollectionName).Document(requestId).UpdateAsync(new Dictionary<string, object>
        {
            { "Status", "returned" },
            { "ReturnDate", returnDate }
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

    public async Task DeleteAsync(string requestId)
    {
        if (_useInMemory)
        {
            InMemoryRequests.TryRemove(requestId, out _);
            await Task.CompletedTask;
            return;
        }

        await _db!.Collection(CollectionName).Document(requestId).DeleteAsync();
    }

    public async Task DeleteMultipleAsync(IEnumerable<string> requestIds)
    {
        if (_useInMemory)
        {
            foreach (var id in requestIds)
            {
                InMemoryRequests.TryRemove(id, out _);
            }
            await Task.CompletedTask;
            return;
        }

        var batch = _db!.StartBatch();
        foreach (var id in requestIds)
        {
            batch.Delete(_db.Collection(CollectionName).Document(id));
        }
        await batch.CommitAsync();
    }
}

