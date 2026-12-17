using Journal.Core;
using Journal.Infrastructure.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MongoDB.Driver;

namespace Journal.Web.Services;

public sealed class CloudinaryImageCleanupService : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMinutes(1);
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<CloudinaryImageCleanupService> _logger;

    public CloudinaryImageCleanupService(
        IServiceScopeFactory scopeFactory,
        ILogger<CloudinaryImageCleanupService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await ProcessReadyRequestsAsync(stoppingToken);
        }
    }

    private async Task ProcessReadyRequestsAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var repository = scope.ServiceProvider
            .GetRequiredService<ICloudinaryImageCleanupRepository>();
        var imageUploader = scope.ServiceProvider.GetRequiredService<IProfileImageUploader>();
        List<CloudinaryImageCleanupRequest> requests;
        try
        {
            requests = await repository.GetReadyAsync(DateTime.UtcNow, 20, cancellationToken);
        }
        catch (MongoException exception)
        {
            _logger.LogError(
                "Could not read Cloudinary image cleanup requests ({ExceptionType}).",
                exception.GetType().Name);
            return;
        }
        catch (TimeoutException exception)
        {
            _logger.LogError(
                "Cloudinary image cleanup queue timed out ({ExceptionType}).",
                exception.GetType().Name);
            return;
        }

        foreach (var request in requests)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await imageUploader.DeleteAsync(request.PublicId, cancellationToken);
                await repository.CompleteAsync(request.Id, cancellationToken);
            }
            catch (ProfileImageUploadException exception)
            {
                var attempts = Math.Min(request.Attempts + 1, 10);
                var retryDelay = TimeSpan.FromMinutes(Math.Min(60 * 24, Math.Pow(2, attempts)));
                try
                {
                    await repository.RecordFailureAsync(
                        request.Id,
                        DateTime.UtcNow.Add(retryDelay),
                        exception.GetType().Name,
                        cancellationToken);
                }
                catch (MongoException queueException)
                {
                    _logger.LogCritical(
                        queueException,
                        "Could not reschedule Cloudinary image cleanup request {RequestId}.",
                        request.Id);
                }
                catch (TimeoutException queueException)
                {
                    _logger.LogCritical(
                        queueException,
                        "Cloudinary image cleanup retry scheduling timed out for request {RequestId}.",
                        request.Id);
                }

                _logger.LogWarning(
                    exception,
                    "Cloudinary image cleanup failed for request {RequestId}; retry scheduled.",
                    request.Id);
            }
            catch (MongoException exception)
            {
                _logger.LogError(
                    exception,
                    "Cloudinary image cleanup request {RequestId} could not be completed.",
                    request.Id);
            }
            catch (TimeoutException exception)
            {
                _logger.LogError(
                    exception,
                    "Cloudinary image cleanup request {RequestId} timed out.",
                    request.Id);
            }
        }
    }
}
