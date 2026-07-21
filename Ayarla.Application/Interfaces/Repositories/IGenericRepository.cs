using System.Linq.Expressions;
using Ayarla.Domain.Common;

namespace Ayarla.Application.Interfaces.Repositories;

public interface IGenericRepositories<T> where T : BaseEntity
{
    Task<T?> GetByIdAsync(Guid id);
    Task<IEnumerable<T>> GetAllAsync();
    Task<IEnumerable<T>> FindAsync(Expression<Func<T, bool>> predicate);
    Task AddAsync(T entity);
    void Update(T entity);
    void Delete(T entity);
}