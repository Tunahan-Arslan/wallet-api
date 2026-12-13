using Microsoft.EntityFrameworkCore;

namespace WalletApi.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options);
