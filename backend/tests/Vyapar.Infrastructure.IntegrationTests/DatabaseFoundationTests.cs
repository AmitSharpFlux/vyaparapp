using Microsoft.EntityFrameworkCore;using Npgsql;using Vyapar.Infrastructure.Persistence;using Xunit;
namespace Vyapar.Infrastructure.IntegrationTests;
public sealed class DatabaseFoundationTests
{
 private static readonly string Admin=$"Host=localhost;Port={Environment.GetEnvironmentVariable("VYAPAR_TEST_POSTGRES_PORT")??"55432"};Database=postgres;Username=vyapar;Password=vyapar_local_only";
 private static readonly string Test=$"Host=localhost;Port={Environment.GetEnvironmentVariable("VYAPAR_TEST_POSTGRES_PORT")??"55432"};Database=vyapar_prompt03_tests;Username=vyapar;Password=vyapar_local_only";
 [Fact]
 public async Task InitialMigrationConstraintsAndRlsWorkOnCleanPostgresql()
 {
  await using(var c=new NpgsqlConnection(Admin)){await c.OpenAsync();await new NpgsqlCommand("DROP DATABASE IF EXISTS vyapar_prompt03_tests WITH (FORCE); CREATE DATABASE vyapar_prompt03_tests;",c).ExecuteNonQueryAsync();}
  var options=new DbContextOptionsBuilder<VyaparDbContext>().UseNpgsql(Test).Options;
  await using(var db=new VyaparDbContext(options,new TenantContext()))await db.Database.MigrateAsync();
  await using var connection=new NpgsqlConnection(Test);await connection.OpenAsync();
  var tenantA=Guid.CreateVersion7();var tenantB=Guid.CreateVersion7();var user=Guid.CreateVersion7();var shopA=Guid.CreateVersion7();var shopB=Guid.CreateVersion7();
  await Exec(connection,$"INSERT INTO tenants(tenant_id,tenant_code,business_name,currency_code,tenant_status,created_at,updated_at) VALUES ('{tenantA}','a','A','INR','active',now(),now()),('{tenantB}','b','B','INR','active',now(),now()); INSERT INTO users(user_id,email,is_email_verified,is_mobile_verified,is_active,created_at,updated_at) VALUES ('{user}','test@example.com',false,false,true,now(),now()); INSERT INTO tenant_users(tenant_user_id,tenant_id,user_id,membership_status,joined_at,created_at) VALUES (gen_random_uuid(),'{tenantA}','{user}','active',now(),now()); INSERT INTO shops(shop_id,tenant_id,shop_name,is_default,is_active,created_at,updated_at) VALUES ('{shopA}','{tenantA}','A Shop',true,true,now(),now()),('{shopB}','{tenantB}','B Shop',true,true,now(),now());");
  await Assert.ThrowsAsync<PostgresException>(()=>Exec(connection,$"INSERT INTO tenant_users(tenant_user_id,tenant_id,user_id,membership_status,joined_at,created_at) VALUES (gen_random_uuid(),'{tenantA}','{user}','active',now(),now())"));
  await Assert.ThrowsAsync<PostgresException>(()=>Exec(connection,$"INSERT INTO shop_settings(shop_setting_id,tenant_id,shop_id,supported_languages,inventory_enabled,gst_enabled,invoice_sequence,created_at,updated_at) VALUES(gen_random_uuid(),'{tenantA}','{shopB}','[]',false,false,0,now(),now())"));
  var tenantContext=new TenantContext();tenantContext.Initialize(tenantA,user,shopA);await using(var filteredDb=new VyaparDbContext(options,tenantContext))Assert.Equal(1,await filteredDb.Shops.CountAsync());
  await Exec(connection,"DO $$ BEGIN IF NOT EXISTS(SELECT FROM pg_roles WHERE rolname='vyapar_test_app') THEN CREATE ROLE vyapar_test_app; END IF; END $$; GRANT USAGE ON SCHEMA public TO vyapar_test_app; GRANT SELECT,INSERT,UPDATE,DELETE ON ALL TABLES IN SCHEMA public TO vyapar_test_app;");
  await using var tx=await connection.BeginTransactionAsync();await Exec(connection,$"SET LOCAL ROLE vyapar_test_app; SELECT set_config('app.current_tenant_id','{tenantA}',true);",tx);var count=Convert.ToInt32(await new NpgsqlCommand("SELECT count(*) FROM shops",connection,tx).ExecuteScalarAsync(),System.Globalization.CultureInfo.InvariantCulture);Assert.Equal(1,count);Assert.Equal(0,await Exec(connection,$"UPDATE shops SET shop_name='blocked' WHERE shop_id='{shopB}'",tx));await tx.RollbackAsync();
  Assert.True(await TableExists(connection,"tenants"));Assert.True(await TableExists(connection,"users"));Assert.True(await TableExists(connection,"tenant_users"));Assert.True(await TableExists(connection,"shops"));Assert.True(await TableExists(connection,"shop_settings"));
 }
 private static async Task<int> Exec(NpgsqlConnection c,string sql,NpgsqlTransaction? tx=null)=>await new NpgsqlCommand(sql,c,tx).ExecuteNonQueryAsync();
 private static async Task<bool> TableExists(NpgsqlConnection c,string table)=>Convert.ToBoolean(await new NpgsqlCommand("SELECT to_regclass('public."+table+"') IS NOT NULL",c).ExecuteScalarAsync(),System.Globalization.CultureInfo.InvariantCulture);
}




