using Microsoft.EntityFrameworkCore;
using StandUp.Data.Entities;

namespace StandUp.Data.Repositories;

public class UserConfigRepository
{
    private readonly AppDbContext _db;

    public UserConfigRepository(AppDbContext db) => _db = db;

    public async Task<UserConfig> GetOrCreateAsync()
    {
        var config = await _db.UserConfigs.FirstOrDefaultAsync();
        if (config != null) return config;

        config = new UserConfig();
        _db.UserConfigs.Add(config);
        await _db.SaveChangesAsync();
        return config;
    }

    public async Task SaveAsync(UserConfig config)
    {
        config.UpdatedAt = DateTime.UtcNow;
        _db.UserConfigs.Update(config);
        await _db.SaveChangesAsync();
    }
}
