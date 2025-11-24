using System.Collections.Concurrent;
using Google.Cloud.Firestore;
using NoSQlICTinventory.Models;

namespace NoSQlICTinventory.Services;

public class LoginHistoryService
{
    private readonly FirestoreDb? _db;
    private readonly bool _useInMemory;
    private static readonly ConcurrentBag<LoginHistory> InMemoryHistory = new();

    public LoginHistoryService(FirestoreDb? db = null, ServiceModeOptions? options = null)
    {
        _db = db;
        _useInMemory = db is null || (options?.UseMockData ?? false);
    }

    public async Task RecordAsync(AppUser user, string ipAddress)
    {
        var entry = new LoginHistory
        {
            Id = Guid.NewGuid().ToString(),
            UserId = user.Id,
            Email = user.Email,
            IpAddress = ipAddress,
            Timestamp = Timestamp.GetCurrentTimestamp()
        };

        if (_useInMemory)
        {
            InMemoryHistory.Add(entry);
            await Task.CompletedTask;
            return;
        }

        await _db!.Collection("loginHistory").Document().SetAsync(entry);
    }

    public async Task<IReadOnlyList<LoginHistory>> GetAllAsync(int limit = 1000)
    {
        if (_useInMemory)
        {
            return await Task.FromResult(InMemoryHistory
                .OrderByDescending(h => h.Timestamp.ToDateTime())
                .Take(limit)
                .ToList());
        }

        QuerySnapshot snapshot = await _db!.Collection("loginHistory")
            .OrderByDescending("Timestamp")
            .Limit(limit)
            .GetSnapshotAsync();
        
        return snapshot.Documents.Select(d => d.ConvertTo<LoginHistory>()).ToList();
    }

    public async Task<IReadOnlyList<LoginHistory>> GetByUserAsync(string userId, int limit = 100)
    {
        if (_useInMemory)
        {
            return await Task.FromResult(InMemoryHistory
                .Where(h => h.UserId == userId)
                .OrderByDescending(h => h.Timestamp.ToDateTime())
                .Take(limit)
                .ToList());
        }

        QuerySnapshot snapshot = await _db!.Collection("loginHistory")
            .WhereEqualTo("UserId", userId)
            .OrderByDescending("Timestamp")
            .Limit(limit)
            .GetSnapshotAsync();
        
        return snapshot.Documents.Select(d => d.ConvertTo<LoginHistory>()).ToList();
    }

    public async Task<IReadOnlyList<LoginHistory>> GetByUserIdAsync(string userId, int limit = 100)
    {
        return await GetByUserAsync(userId, limit);
    }
}

