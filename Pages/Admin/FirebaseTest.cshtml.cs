using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Google.Cloud.Firestore;
using NoSQlICTinventory.Models;

namespace NoSQlICTinventory.Pages.Admin;

[Authorize(Policy = "AdminOnly")]
public class FirebaseTestModel : PageModel
{
    private readonly FirestoreDb? _firestore;
    private readonly ServiceModeOptions _serviceMode;

    public FirebaseTestModel(FirestoreDb? firestore, ServiceModeOptions serviceMode)
    {
        _firestore = firestore;
        _serviceMode = serviceMode;
    }

    public string Status { get; set; } = "";
    public string Message { get; set; } = "";
    public bool IsConnected { get; set; }

    public async Task OnGetAsync()
    {
        if (_serviceMode.UseMockData)
        {
            Status = "Mock Mode";
            Message = "Application is running in mock mode. Firebase is not connected.";
            IsConnected = false;
            return;
        }

        if (_firestore == null)
        {
            Status = "Not Connected";
            Message = "Firestore client is not initialized.";
            IsConnected = false;
            return;
        }

        try
        {
            // Test connection by trying to access Firestore
            var collection = _firestore.Collection("_test");
            var query = await collection.Limit(1).GetSnapshotAsync();
            
            Status = "Connected";
            Message = $"Successfully connected to Firebase! Project: {_firestore.ProjectId}";
            IsConnected = true;
        }
        catch (Exception ex)
        {
            Status = "Error";
            Message = $"Connection test failed: {ex.Message}";
            IsConnected = false;
        }
    }
}


