using System;

namespace RedRouter.Providers
{
    public class QuotaExceededException : Exception
    {
        public int? RetryAfterSeconds { get; }

        public QuotaExceededException() { }

        public QuotaExceededException(string message) : base(message) { }

        public QuotaExceededException(string message, int? retryAfterSeconds) : base(message)
        {
            RetryAfterSeconds = retryAfterSeconds;
        }
    }
}
