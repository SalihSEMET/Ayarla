using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Ayarla.Infrastructure.Persistence.Contexts;
public class TenantModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime)
    {
        if(context is AppDbContext appDbContext)
        {
            return (context.GetType(), appDbContext.TenantSchema ?? "dbo", designTime);
        }
        return (context.GetType(), designTime);
    }
}