using System.Data.Common;using Microsoft.EntityFrameworkCore.Diagnostics;using Npgsql;using Vyapar.Application.Common.Interfaces;
namespace Vyapar.Infrastructure.Persistence.Interceptors;
public sealed class TenantTransactionInterceptor(ITenantContext tenant):DbTransactionInterceptor
{
 public override async ValueTask<DbTransaction> TransactionStartedAsync(DbConnection connection,TransactionEndEventData eventData,DbTransaction result,CancellationToken cancellationToken=default){if(tenant.IsTenantResolved)await SetAsync((NpgsqlConnection)connection,(NpgsqlTransaction)result,cancellationToken);return result;}
 private async Task SetAsync(NpgsqlConnection c,NpgsqlTransaction tx,CancellationToken cancellationToken){await using var cmd=c.CreateCommand();cmd.Transaction=tx;cmd.CommandText="SELECT set_config('app.current_tenant_id', @tenant, true), set_config('app.current_user_id', @user, true), set_config('app.current_shop_id', @shop, true)";cmd.Parameters.AddWithValue("tenant",tenant.CurrentTenantId!.Value.ToString());cmd.Parameters.AddWithValue("user",tenant.CurrentUserId!.Value.ToString());cmd.Parameters.AddWithValue("shop",tenant.CurrentShopId!.Value.ToString());await cmd.ExecuteNonQueryAsync(cancellationToken);}
}


