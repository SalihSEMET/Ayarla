using Ayarla.Infrastructure.Persistence.Contexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Ayarla.Infrastructure.Demo;

// Eight recyclable slots bound EF model-cache growth; visitor IDs are not keys.
public sealed class DemoModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime) => context is AppDbContext app
        ? (context.GetType(), app.DemoWorkspace?.Enabled == true, app.DemoWorkspace?.Slot, designTime)
        : (object)(context.GetType(), designTime);
}
