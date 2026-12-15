using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using PjesSeap.Api.Dados;
using PjesSeap.Api.Modelos;

namespace PjesSeap.Api.Servicos;

/// <summary>
/// Cache curto da escala publicada, que às 16h é lida por centenas de policiais ao mesmo tempo. A chave leva uma
/// versão que muda a cada gravação de dado que aparece na escala (escala, publicação, custódia, detento, local...),
/// então qualquer alteração da Central, despublicar inclusive, vale na leitura seguinte. O prazo curto cobre o que
/// muda fora desta API (cadastros da Carteira).
/// </summary>
public class CacheEscala
{
    public static readonly TimeSpan Prazo = TimeSpan.FromSeconds(60);
    private readonly IMemoryCache _cache;
    private long _versao;

    public CacheEscala(IMemoryCache cache) => _cache = cache;

    public long Versao => Interlocked.Read(ref _versao);
    public void Invalidar() => Interlocked.Increment(ref _versao);

    public async Task<T> ObterAsync<T>(string chave, Func<Task<T>> gerar)
    {
        // A versão é lida antes de gerar: se algo for gravado durante a consulta, o resultado fica sob a versão velha
        // e não é servido de novo.
        var k = $"{chave}:{Versao}";
        if (_cache.TryGetValue(k, out T? v) && v is not null) return v;
        v = await gerar();
        _cache.Set(k, v, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = Prazo, Size = 1 });
        return v;
    }

    /// <summary>Tipos cuja gravação muda o que a escala mostra.</summary>
    internal static readonly HashSet<Type> TiposDaEscala = new()
    {
        typeof(Escala), typeof(Publicacao), typeof(Custodia), typeof(Detento), typeof(Local), typeof(RegiaoAtuacao),
        typeof(PolicialPjes), typeof(Modalidade),
    };
}

/// <summary>Invalida o <see cref="CacheEscala"/> depois de gravar (e de novo no commit, quando há transação).</summary>
public class CacheEscalaInterceptor : SaveChangesInterceptor, IDbTransactionInterceptor
{
    private readonly CacheEscala _cache;
    private bool _pendente;

    public CacheEscalaInterceptor(CacheEscala cache) => _cache = cache;

    private void Marcar(DbContext? ctx)
    {
        if (ctx is null) return;
        if (ctx.ChangeTracker.Entries().Any(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
                                                 && CacheEscala.TiposDaEscala.Contains(e.Metadata.ClrType)))
            _pendente = true;
    }

    private void Aplicar(DbContext? ctx)
    {
        if (!_pendente) return;
        _cache.Invalidar();
        // Com transação aberta, invalida de novo no commit (leituras feitas entre a gravação e o commit viram velhas).
        if (ctx?.Database.CurrentTransaction is null) _pendente = false;
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData e, InterceptionResult<int> r) { Marcar(e.Context); return r; }
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData e, InterceptionResult<int> r, CancellationToken ct = default)
    { Marcar(e.Context); return ValueTask.FromResult(r); }
    public override int SavedChanges(SaveChangesCompletedEventData e, int r) { Aplicar(e.Context); return r; }
    public override ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData e, int r, CancellationToken ct = default)
    { Aplicar(e.Context); return ValueTask.FromResult(r); }

    public void TransactionCommitted(DbTransaction t, TransactionEndEventData e) => Commit();
    public Task TransactionCommittedAsync(DbTransaction t, TransactionEndEventData e, CancellationToken ct = default) { Commit(); return Task.CompletedTask; }
    public void TransactionRolledBack(DbTransaction t, TransactionEndEventData e) => _pendente = false;
    public Task TransactionRolledBackAsync(DbTransaction t, TransactionEndEventData e, CancellationToken ct = default) { _pendente = false; return Task.CompletedTask; }

    private void Commit()
    {
        if (!_pendente) return;
        _cache.Invalidar();
        _pendente = false;
    }
}
