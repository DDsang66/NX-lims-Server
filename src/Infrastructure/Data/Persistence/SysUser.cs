using System;
using System.Collections.Generic;

namespace NX_lims_Softlines_Command_System.src.Infrastructure.Data.Persistence;

public partial class SysUser
{
    public string UserId { get; set; } = null!;

    public string UserName { get; set; } = null!;

    public string PassWord { get; set; } = null!;

    public string? NickName { get; set; }

    public string? EmployeeId { get; set; }

    public string Role { get; set; } = null!;

    public byte Status { get; set; }

    public int LoginFailCount { get; set; }

    public DateTime? CreateTime { get; set; }

    public DateTime? UpdatedTime { get; set; }

    public string? LastLoginIp { get; set; }

    public bool MustChangePassword { get; set; }

    public DateTime? PasswordResetAt { get; set; }

    public string? ResetBy { get; set; }

    public string? ResetReason { get; set; }
}
