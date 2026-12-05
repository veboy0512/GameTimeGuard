using System;
using System.Security.Cryptography;
using System.Text;

namespace GameTimeGuard.Service
{
    internal static class PinHasher
    {
        public static bool IsValidPassword(string value)
        {
            return !string.IsNullOrWhiteSpace(value) && value.Length >= 4 && value.Length <= 32;
        }

        public static bool IsValidPin(string pin)
        {
            return IsValidPassword(pin);
        }

        public static void Create(string pin, out string hash, out string salt)
        {
            var saltBytes = new byte[16];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(saltBytes);
            }

            using (var derive = new Rfc2898DeriveBytes(pin, saltBytes, 100000, HashAlgorithmName.SHA256))
            {
                hash = Convert.ToBase64String(derive.GetBytes(32));
            }

            salt = Convert.ToBase64String(saltBytes);
        }

        public static bool Verify(string pin, string hash, string salt)
        {
            if (!IsValidPassword(pin) || string.IsNullOrWhiteSpace(hash) || string.IsNullOrWhiteSpace(salt))
            {
                return false;
            }

            try
            {
                var saltBytes = Convert.FromBase64String(salt);
                var expected = Convert.FromBase64String(hash);
                using (var derive = new Rfc2898DeriveBytes(pin, saltBytes, 100000, HashAlgorithmName.SHA256))
                {
                    var actual = derive.GetBytes(expected.Length);
                    return FixedTimeEquals(actual, expected);
                }
            }
            catch
            {
                return false;
            }
        }

        private static bool FixedTimeEquals(byte[] left, byte[] right)
        {
            if (left == null || right == null || left.Length != right.Length) return false;
            var diff = 0;
            for (var i = 0; i < left.Length; i++)
            {
                diff |= left[i] ^ right[i];
            }

            return diff == 0;
        }
    }
}
