using Google.Cloud.Firestore;

namespace NoSQlICTinventory.Models;

[FirestoreData]
public class BorrowRequest
{
    [FirestoreProperty] public string Id { get; set; } = string.Empty;
    [FirestoreProperty] public string ProductId { get; set; } = string.Empty;
    [FirestoreProperty] public string ProductName { get; set; } = string.Empty;
    [FirestoreProperty] public string UserId { get; set; } = string.Empty;
    [FirestoreProperty] public string UserEmail { get; set; } = string.Empty;
    [FirestoreProperty] public string Status { get; set; } = "pending"; // pending, approved, rejected
    [FirestoreProperty] public string? Reason { get; set; }
    [FirestoreProperty] public Timestamp RequestedAt { get; set; }
    [FirestoreProperty] public Timestamp? ProcessedAt { get; set; }
    [FirestoreProperty] public string? ProcessedBy { get; set; }
    [FirestoreProperty] public string? RejectionReason { get; set; }
}

