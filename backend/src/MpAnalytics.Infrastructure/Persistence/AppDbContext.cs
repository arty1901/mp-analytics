using Microsoft.EntityFrameworkCore;

namespace MpAnalytics.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options);
