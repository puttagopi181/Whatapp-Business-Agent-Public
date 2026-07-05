namespace WhatsAppAI.Domain.Interfaces;

public interface IImageStorageService
{
    bool IsConfigured { get; }
    Task<(string Url, string PublicId)> UploadImageAsync(Stream stream, string fileName, CancellationToken cancellationToken = default);
    Task<(string Url, string PublicId)> UploadVideoAsync(Stream stream, string fileName, CancellationToken cancellationToken = default);
}
