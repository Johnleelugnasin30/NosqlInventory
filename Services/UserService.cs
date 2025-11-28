using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using Google.Cloud.Firestore;
using NoSQlICTinventory.Models;

namespace NoSQlICTinventory.Services;

public class UserService
{
    private readonly FirestoreDb? _db;
    private readonly bool _useInMemory;
    private const string CollectionName = "users";
    private static readonly ConcurrentDictionary<string, AppUser> InMemoryUsers = new();
    private static bool _seeded;

    public UserService(FirestoreDb? db = null, ServiceModeOptions? options = null)
    {
        _db = db;
        _useInMemory = db is null || (options?.UseMockData ?? false);

        if (_useInMemory)
        {
            SeedInMemoryData();
        }
    }

    public async Task<AppUser?> GetByEmailAsync(string email)
    {
        if (_useInMemory)
        {
            string key = email.ToLower();
            AppUser? match = InMemoryUsers.Values.FirstOrDefault(u => u.Email == key);
            return await Task.FromResult(match);
        }

        QuerySnapshot snapshot = await _db!.Collection(CollectionName)
            .WhereEqualTo("Email", email.ToLower())
            .Limit(1)
            .GetSnapshotAsync();

        return snapshot.Documents.FirstOrDefault()?.ConvertTo<AppUser>();
    }

    public async Task<AppUser?> GetByIdAsync(string id)
    {
        if (_useInMemory)
        {
            InMemoryUsers.TryGetValue(id, out var user);
            return await Task.FromResult(user);
        }

        DocumentSnapshot snap = await _db!.Collection(CollectionName).Document(id).GetSnapshotAsync();
        return snap.Exists ? snap.ConvertTo<AppUser>() : null;
    }

    public async Task<string> CreateAsync(string email, string passwordHash)
    {
        if (_useInMemory)
        {
            var user = new AppUser
            {
                Id = Guid.NewGuid().ToString(),
                Email = email.ToLower(),
                PasswordHash = passwordHash,
                CreatedAt = Timestamp.GetCurrentTimestamp()
            };
            InMemoryUsers[user.Id] = user;
            return await Task.FromResult(user.Id);
        }

        DocumentReference doc = _db!.Collection(CollectionName).Document();
        var firestoreUser = new AppUser
        {
            Id = doc.Id,
            Email = email.ToLower(),
            PasswordHash = passwordHash,
            CreatedAt = Timestamp.GetCurrentTimestamp()
        };
        await doc.SetAsync(firestoreUser);
        return doc.Id;
    }

    public async Task<string> CreateUserAsync(AppUser user)
    {
        if (_useInMemory)
        {
            if (string.IsNullOrEmpty(user.Id))
            {
                user.Id = Guid.NewGuid().ToString();
            }
            user.Email = user.Email.ToLower();
            if (user.CreatedAt == null)
            {
                user.CreatedAt = Timestamp.GetCurrentTimestamp();
            }
            InMemoryUsers[user.Id] = user;
            return await Task.FromResult(user.Id);
        }

        DocumentReference doc = string.IsNullOrEmpty(user.Id) 
            ? _db!.Collection(CollectionName).Document() 
            : _db!.Collection(CollectionName).Document(user.Id);
        
        user.Id = doc.Id;
        user.Email = user.Email.ToLower();
        if (user.CreatedAt == null)
        {
            user.CreatedAt = Timestamp.GetCurrentTimestamp();
        }
        await doc.SetAsync(user);
        return doc.Id;
    }

    public async Task ApproveAsync(string userId)
    {
        if (_useInMemory)
        {
            if (InMemoryUsers.TryGetValue(userId, out var user))
            {
                user.Status = "approved";
                user.ApprovedAt = Timestamp.GetCurrentTimestamp();
                InMemoryUsers[userId] = user;
            }
            return;
        }

        await _db!.Collection(CollectionName).Document(userId).UpdateAsync(new Dictionary<string, object>
        {
            { "Status", "approved" },
            { "ApprovedAt", Timestamp.GetCurrentTimestamp() }
        });
    }

    public async Task UpdateLastLoginAsync(string userId)
    {
        if (_useInMemory)
        {
            if (InMemoryUsers.TryGetValue(userId, out var user))
            {
                user.LastLoginAt = Timestamp.GetCurrentTimestamp();
                InMemoryUsers[userId] = user;
            }
            return;
        }

        await _db!.Collection(CollectionName).Document(userId)
            .UpdateAsync("LastLoginAt", Timestamp.GetCurrentTimestamp());
    }

    public async Task<IReadOnlyList<AppUser>> GetAllAsync()
    {
        if (_useInMemory)
        {
            return await Task.FromResult(InMemoryUsers.Values.ToList());
        }

        QuerySnapshot snapshot = await _db!.Collection(CollectionName).GetSnapshotAsync();
        return snapshot.Documents.Select(d => d.ConvertTo<AppUser>()).ToList();
    }

    public async Task RejectAsync(string userId)
    {
        if (_useInMemory)
        {
            InMemoryUsers.TryRemove(userId, out _);
            return;
        }

        await _db!.Collection(CollectionName).Document(userId).DeleteAsync();
    }

    public async Task UpdateRoleAndStatusAsync(string userId, string role, string status)
    {
        if (_useInMemory)
        {
            if (InMemoryUsers.TryGetValue(userId, out var user))
            {
                user.Role = role;
                user.Status = status;
                if (status == "approved")
                {
                    user.ApprovedAt = Timestamp.GetCurrentTimestamp();
                }
                InMemoryUsers[userId] = user;
            }
            return;
        }

        var updates = new Dictionary<string, object>
        {
            { "Role", role },
            { "Status", status }
        };
        
        if (status == "approved")
        {
            updates["ApprovedAt"] = Timestamp.GetCurrentTimestamp();
        }

        await _db!.Collection(CollectionName).Document(userId).UpdateAsync(updates);
    }

    public async Task UpdateUserAsync(string userId, string email, string role, string status, string? nickname = null, string? profilePictureUrl = null)
    {
        if (_useInMemory)
        {
            if (InMemoryUsers.TryGetValue(userId, out var user))
            {
                user.Email = email.ToLower();
                user.Role = role;
                user.Status = status;
                if (nickname != null) user.Nickname = nickname;
                if (profilePictureUrl != null) user.ProfilePictureUrl = profilePictureUrl;
                if (status == "approved" && user.ApprovedAt == null)
                {
                    user.ApprovedAt = Timestamp.GetCurrentTimestamp();
                }
                InMemoryUsers[userId] = user;
            }
            return;
        }

        var updates = new Dictionary<string, object>
        {
            { "Email", email.ToLower() },
            { "Role", role },
            { "Status", status }
        };
        
        if (nickname != null) updates["Nickname"] = nickname;
        if (profilePictureUrl != null) updates["ProfilePictureUrl"] = profilePictureUrl;
        
        if (status == "approved")
        {
            var existingUser = await GetByIdAsync(userId);
            if (existingUser?.ApprovedAt == null)
            {
                updates["ApprovedAt"] = Timestamp.GetCurrentTimestamp();
            }
        }

        await _db!.Collection(CollectionName).Document(userId).UpdateAsync(updates);
    }

    public async Task DeleteUserAsync(string userId)
    {
        await RejectAsync(userId);
    }

    public async Task UpdatePasswordAsync(string userId, string newPasswordHash)
    {
        if (_useInMemory)
        {
            if (InMemoryUsers.TryGetValue(userId, out var user))
            {
                user.PasswordHash = newPasswordHash;
                InMemoryUsers[userId] = user;
            }
            return;
        }

        await _db!.Collection(CollectionName).Document(userId).UpdateAsync("PasswordHash", newPasswordHash);
    }

    public async Task UpdateProfileAsync(string userId, string? nickname, string? profilePictureUrl)
    {
        if (_useInMemory)
        {
            if (InMemoryUsers.TryGetValue(userId, out var user))
            {
                user.Nickname = nickname;
                user.ProfilePictureUrl = profilePictureUrl;
                InMemoryUsers[userId] = user;
            }
            return;
        }

        var updates = new Dictionary<string, object>();
        // Always update nickname (even if empty string to clear it)
        updates["Nickname"] = nickname ?? "";
        if (profilePictureUrl != null)
        {
            updates["ProfilePictureUrl"] = profilePictureUrl;
        }

        await _db!.Collection(CollectionName).Document(userId).UpdateAsync(updates);
    }

    private void SeedInMemoryData()
    {
        if (_seeded)
        {
            return;
        }

        // Admin account - will be created/updated by AdminInitializationService
        var admin = new AppUser
        {
            Id = Guid.NewGuid().ToString(),
            Email = "admin",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("admin123"),
            Role = "admin",
            Status = "approved",
            CreatedAt = Timestamp.GetCurrentTimestamp(),
            ApprovedAt = Timestamp.GetCurrentTimestamp()
        };
        
        var user = new AppUser
        {
            Id = Guid.NewGuid().ToString(),
            Email = "user@example.com",
            PasswordHash = BCrypt.Net.BCrypt.HashPassword("UserPass123!"),
            Role = "user",
            Status = "approved",
            CreatedAt = Timestamp.GetCurrentTimestamp(),
            ApprovedAt = Timestamp.GetCurrentTimestamp()
        };

        InMemoryUsers[admin.Id] = admin;
        InMemoryUsers[user.Id] = user;
        _seeded = true;
    }
}

