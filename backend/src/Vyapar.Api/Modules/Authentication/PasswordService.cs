using Microsoft.AspNetCore.Identity;using Vyapar.Domain.Entities.Users;
namespace Vyapar.Api.Modules.Authentication;
public sealed class PasswordService(IPasswordHasher<User> hasher){public string Hash(User user,string password)=>hasher.HashPassword(user,password);public bool Verify(User user,string hash,string password)=>hasher.VerifyHashedPassword(user,hash,password)!=PasswordVerificationResult.Failed;
/// <summary>Spends the same time as a real check, so a sign-in for an unknown e-mail cannot be told apart by timing.</summary>
public void VerifyDummy(string password){var dummy=new User{Email="nobody@invalid"};hasher.VerifyHashedPassword(dummy,DummyHash.Value,password);}
private static readonly Lazy<string> DummyHash=new(()=>new PasswordHasher<User>().HashPassword(new User{Email="nobody@invalid"},Guid.NewGuid().ToString("N")));}
