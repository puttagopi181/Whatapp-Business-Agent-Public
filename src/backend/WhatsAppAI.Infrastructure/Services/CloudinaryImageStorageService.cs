using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using Microsoft.Extensions.Logging;
using WhatsAppAI.Domain.Interfaces;
using WhatsAppAI.Infrastructure.Storage;

namespace WhatsAppAI.Infrastructure.Services;

public class CloudinaryImageStorageService : IImageStorageService
{
    private readonly Cloudinary? _cloudinary;
    private readonly CloudinaryOptions _options;
    private readonly ILogger<CloudinaryImageStorageService> _logger;

    public CloudinaryImageStorageService(
        CloudinaryOptions options,
        ILogger<CloudinaryImageStorageService> logger)
    {
        _options = options;
        _logger = logger;

        if (options.IsConfigured)
        {
            var account = new Account(options.CloudName, options.ApiKey, options.ApiSecret);
            _cloudinary = new Cloudinary(account);
        }
    }

    public bool IsConfigured => _cloudinary is not null;

    public async Task<(string Url, string PublicId)> UploadImageAsync(
        Stream stream,
        string fileName,
        CancellationToken cancellationToken = default)
    {
        if (_cloudinary is null)
        {
            throw new InvalidOperationException(
                "Cloudinary is not configured. Set Cloudinary:CloudName, ApiKey, and ApiSecret in appsettings or user secrets.");
        }

        var publicId = $"{_options.Folder}/{Guid.NewGuid():N}_{Path.GetFileNameWithoutExtension(fileName)}";

        var uploadParams = new ImageUploadParams
        {
            File = new FileDescription(fileName, stream),
            PublicId = publicId,
            Folder = _options.Folder,
            Overwrite = false
        };

        _logger.LogInformation("Uploading image to Cloudinary: {PublicId}", publicId);

        var result = await _cloudinary.UploadAsync(uploadParams, cancellationToken);

        if (result.Error is not null)
        {
            _logger.LogError("Cloudinary upload failed: {Message}", result.Error.Message);
            throw new InvalidOperationException($"Image upload failed: {result.Error.Message}");
        }

        return (result.SecureUrl.ToString(), result.PublicId);
    }

    public async Task<(string Url, string PublicId)> UploadVideoAsync(
        Stream stream,
        string fileName,
        CancellationToken cancellationToken = default)
    {
        if (_cloudinary is null)
        {
            throw new InvalidOperationException(
                "Cloudinary is not configured. Set Cloudinary:CloudName, ApiKey, and ApiSecret in appsettings or user secrets.");
        }

        var publicId = $"{_options.VideoFolder}/{Guid.NewGuid():N}_{Path.GetFileNameWithoutExtension(fileName)}";

        var uploadParams = new VideoUploadParams
        {
            File = new FileDescription(fileName, stream),
            PublicId = publicId,
            Folder = _options.VideoFolder,
            Overwrite = false
        };

        _logger.LogInformation("Uploading video to Cloudinary: {PublicId}", publicId);

        var result = await _cloudinary.UploadAsync(uploadParams, cancellationToken);

        if (result.Error is not null)
        {
            _logger.LogError("Cloudinary video upload failed: {Message}", result.Error.Message);
            throw new InvalidOperationException($"Video upload failed: {result.Error.Message}");
        }

        return (result.SecureUrl.ToString(), result.PublicId);
    }
}
