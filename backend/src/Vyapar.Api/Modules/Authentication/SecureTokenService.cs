using System.Security.Cryptography;using System.Text;
namespace Vyapar.Api.Modules.Authentication;
public static class SecureTokenService{public static string Create()=>Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)).Replace('+','-').Replace('/','_');public static string Hash(string token)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));}
