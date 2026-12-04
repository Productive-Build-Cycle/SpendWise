using System;
using System.Collections.Generic;
using System.Text;

namespace SpendWise.Domain.Enums
{
    public enum IdempotencyStatus
    {
        InProgress = 1,
        Completed = 2
    }
}
