using Microsoft.AspNetCore.Identity;using Vyapar.Domain.Entities.Users;
namespace Vyapar.Api.Modules.Authentication;
public sealed class PasswordService(IPasswordHasher<User> hasher){public string Hash(User user,string password)=>hasher.HashPassword(user,password);public bool Verify(User user,string hash,string password)=>hasher.VerifyHashedPassword(user,hash,password)!=PasswordVerificationResult.Failed;}
