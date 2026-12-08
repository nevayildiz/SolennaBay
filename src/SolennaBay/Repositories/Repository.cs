using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using SolennaBay.Data;

namespace SolennaBay.Repositories;

/// <summary>Tüm tablolar için ortak veri erişim sözleşmesi (ARAYÜZ + GENERIC).</summary>
public interface IRepository<T> where T : class
{
    Task<List<T>> TumunuGetirAsync();
    Task<T?> IdIleGetirAsync(int id);
    Task<List<T>> BulAsync(Expression<Func<T, bool>> kosul);
    Task<int> SayAsync(Expression<Func<T, bool>>? kosul = null);
    Task EkleAsync(T varlik);
    Task GuncelleAsync(T varlik);
    Task SilAsync(T varlik);
}

/// <summary>
/// IRepository'nin EF Core ile genel uygulaması. Özel sorgular gereken tablolar bu sınıftan
/// türeyip yeni metotlar ekler (ör. RezervasyonRepository).
/// </summary>
public class Repository<T> : IRepository<T> where T : class
{
    protected readonly OtelDbContext Db;
    protected DbSet<T> Tablo => Db.Set<T>();

    public Repository(OtelDbContext db) => Db = db;

    public virtual Task<List<T>> TumunuGetirAsync() => Tablo.AsNoTracking().ToListAsync();

    public virtual async Task<T?> IdIleGetirAsync(int id) => await Tablo.FindAsync(id);

    public virtual Task<List<T>> BulAsync(Expression<Func<T, bool>> kosul) =>
        Tablo.AsNoTracking().Where(kosul).ToListAsync();

    public virtual Task<int> SayAsync(Expression<Func<T, bool>>? kosul = null) =>
        kosul is null ? Tablo.CountAsync() : Tablo.CountAsync(kosul);

    public virtual async Task EkleAsync(T varlik)
    {
        await Tablo.AddAsync(varlik);
        await Db.SaveChangesAsync();
    }

    public virtual async Task GuncelleAsync(T varlik)
    {
        Tablo.Update(varlik);
        await Db.SaveChangesAsync();
    }

    public virtual async Task SilAsync(T varlik)
    {
        Tablo.Remove(varlik);
        await Db.SaveChangesAsync();
    }
}
