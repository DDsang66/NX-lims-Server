using Microsoft.EntityFrameworkCore;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.UserContext;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.UserContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Contract.Repository;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;
using NX_lims_Softlines_Command_System.src.Infrastructure.Data.Persistence;

namespace NX_lims_Softlines_Command_System.src.Infrastructure.Data.Repository.UserRepos
{
    /// <summary>
    /// 用户聚合的持久化实现。
    /// 基于反向工程生成的 <see cref="SysUser"/>（映射表 <c>dbo.sys_user</c>）实现
    /// <see cref="IUserRepository"/> 端口，负责 PO 与领域聚合之间的双向转换。
    /// </summary>
    public class UserRepository : IScopedDependency, IUserRepository
    {
        private readonly dbContext _dbContext;

        /// <summary>
        /// 初始化仓储。
        /// </summary>
        /// <param name="dbContext">EF 上下文，生命周期为 Scoped，与本仓储一致。</param>
        public UserRepository(dbContext dbContext)
        {
            _dbContext = dbContext;
        }

        /// <summary>按登录账号精确查询用户。</summary>
        /// <param name="userName">登录账号（对应 user_name 列）。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>找到返回用户聚合；未找到返回 null。</returns>
        public async Task<User?> FindByUserNameAsync(string userName, CancellationToken ct)
        {
            var po = await _dbContext.SysUsers
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.UserName == userName, ct);

            return po is null ? null : MapToDomain(po);
        }

        /// <summary>按用户聚合主键查询用户。</summary>
        /// <param name="id">用户聚合主键。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>找到返回用户聚合；未找到返回 null。</returns>
        public async Task<User?> GetByIdAsync(UserId id, CancellationToken ct)
        {
            var storageKey = ToStorageKey(id);
            var po = await _dbContext.SysUsers
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.UserId == storageKey, ct);

            return po is null ? null : MapToDomain(po);
        }

        /// <summary>
        /// 按「账号 / 工号 / 昵称」任一维度匹配用户，保留历史密码重置接口的多字段定位口径。
        /// </summary>
        /// <param name="identifier">账号、工号或昵称之一。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>找到返回用户聚合；未找到返回 null。</returns>
        public async Task<User?> FindByIdentifierAsync(string identifier, CancellationToken ct)
        {
            // 命中多个字段时按「账号优先、其次工号、最后昵称」排序，避免同一标识指向不同用户产生歧义
            var po = await _dbContext.SysUsers
                .AsNoTracking()
                .Where(x => x.UserName == identifier || x.EmployeeId == identifier || x.NickName == identifier)
                .OrderBy(x => x.UserName == identifier
                    ? 0
                    : x.EmployeeId == identifier
                        ? 1
                        : 2)
                .FirstOrDefaultAsync(ct);

            return po is null ? null : MapToDomain(po);
        }

        /// <summary>判断登录账号是否已存在。</summary>
        /// <param name="userName">登录账号。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>存在返回 true。</returns>
        public Task<bool> ExistsByUserNameAsync(string userName, CancellationToken ct)
        {
            return _dbContext.SysUsers.AsNoTracking().AnyAsync(x => x.UserName == userName, ct);
        }

        /// <summary>新增用户记录。</summary>
        /// <param name="user">待持久化的用户聚合，其 <see cref="User.PassWord"/> 必须是哈希值。</param>
        /// <param name="ct">取消令牌。</param>
        public async Task AddAsync(User user, CancellationToken ct)
        {
            var po = MapToPo(user);
            await _dbContext.SysUsers.AddAsync(po, ct);
        }

        /// <summary>更新指定用户的密码哈希。</summary>
        /// <param name="id">用户聚合主键。</param>
        /// <param name="passwordHash">新的密码哈希值。</param>
        /// <param name="ct">取消令牌。</param>
        /// <exception cref="InvalidOperationException">目标用户记录不存在时抛出。</exception>
        public async Task UpdatePasswordAsync(UserId id, string passwordHash, CancellationToken ct)
        {
            var storageKey = ToStorageKey(id);
            var po = await _dbContext.SysUsers.FirstOrDefaultAsync(x => x.UserId == storageKey, ct)
                     ?? throw new InvalidOperationException($"更新密码失败：用户记录不存在（userId={storageKey}）");

            po.PassWord = passwordHash;
            po.UpdatedTime = DateTime.Now;
        }

        /// <summary>
        /// 按聚合当前状态整体更新用户记录。
        /// </summary>
        /// <param name="user">携带最新状态的用户聚合。</param>
        /// <param name="ct">取消令牌。</param>
        /// <exception cref="InvalidOperationException">目标用户记录不存在时抛出。</exception>
        public async Task UpdateAsync(User user, CancellationToken ct)
        {
            var storageKey = ToStorageKey(user.Id);
            var po = await _dbContext.SysUsers.FirstOrDefaultAsync(x => x.UserId == storageKey, ct)
                     ?? throw new InvalidOperationException($"更新失败：用户记录不存在（userId={storageKey}）");

            // 主键不参与更新，其余字段整体覆盖；审计四列（must_change_password 等）当前不参与读写，保持库中原值
            po.UserName = user.UserName;
            po.PassWord = user.PassWord;
            po.NickName = user.NickName;
            po.EmployeeId = user.EmployeeId;
            po.Role = user.Role;
            po.Status = (byte)user.Status;
            po.LoginFailCount = user.LoginFailCount;
            po.CreateTime = user.CreateTime;
            po.UpdatedTime = user.UpdatedTime ?? DateTime.Now;
            po.LastLoginIp = user.LastLoginIp;
        }

        /// <summary>原子登记一次登录成功：失败计数归零，并更新登录时间与来源 IP。</summary>
        /// <param name="id">用户聚合主键。</param>
        /// <param name="lastLoginIp">登录来源 IP，可为空。</param>
        /// <param name="ct">取消令牌。</param>
        public async Task ResetLoginFailureAsync(UserId id, string? lastLoginIp, CancellationToken ct)
        {
            var storageKey = ToStorageKey(id);
            var po = await _dbContext.SysUsers.FirstOrDefaultAsync(x => x.UserId == storageKey, ct);
            if (po is null)
            {
                // 登录成功路径上找不到记录属于数据异常，静默放过会让调用方误以为状态已更新
                throw new InvalidOperationException($"重置登录失败计数时用户记录不存在（userId={storageKey}）");
            }

            po.LoginFailCount = 0;
            po.UpdatedTime = DateTime.Now;
            po.LastLoginIp = lastLoginIp;
        }

        /// <summary>
        /// 原子登记一次登录失败：失败计数加一，累计达到阈值时同时把账号状态置为锁定。
        /// </summary>
        /// <param name="id">用户聚合主键。</param>
        /// <param name="lockThreshold">锁定阈值，调用方应传 <see cref="UserLoginPolicy.LockThreshold"/>。</param>
        /// <param name="ct">取消令牌。</param>
        /// <returns>本次更新后的累计失败次数；用户不存在返回 0。并发下该值可能略大于本请求实际累计值，仅用于告警判定。</returns>
        public async Task<int> RegisterLoginFailureAsync(UserId id, int lockThreshold, CancellationToken ct)
        {
            var storageKey = ToStorageKey(id);
            var now = DateTime.Now;

            // 用 ExecuteUpdateAsync 让「自增 + 锁定判定」在数据库端以单条 UPDATE 完成，
            // 不能写成「查出来 +1 再 SaveChanges」——那种读改写方式在并发登录下会互相覆盖计数，
            // 攻击者可借并发请求压住失败次数从而绕过锁定阈值。
            // 同一 UPDATE 内各 SET 均基于更新前的旧值，因此阈值判断用「旧值 + 1」，语义与手写 SQL 一致。
            var affected = await _dbContext.SysUsers
                .Where(x => x.UserId == storageKey)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(x => x.LoginFailCount, x => x.LoginFailCount + 1)
                        .SetProperty(x => x.Status, x => (byte)(x.LoginFailCount + 1 >= lockThreshold ? 0 : x.Status))
                        .SetProperty(x => x.UpdatedTime, now),
                    ct);

            if (affected == 0)
            {
                return 0;
            }

            // ExecuteUpdateAsync 不提供 OUTPUT 等价物，无法在同一条语句内回读累计值，
            // 故再查一次库。两次往返之间若有并发写入，返回值可能略大于本请求的实际累计值，
            // 只会让调用方的「已锁定」告警日志多记一次；锁定本身已在上面那条 UPDATE 内原子完成，安全语义不受影响。
            return await _dbContext.SysUsers
                .AsNoTracking()
                .Where(x => x.UserId == storageKey)
                .Select(x => x.LoginFailCount)
                .FirstOrDefaultAsync(ct);
        }

        /// <summary>
        /// 把聚合主键序列化为数据库 user_id 列的存储形式。
        /// </summary>
        /// <param name="id">用户聚合主键。</param>
        /// <returns>32 位十六进制字符串，长度满足 varchar(50)。</returns>
        private static string ToStorageKey(UserId id) => id.Value.ToString("N");

        /// <summary>
        /// 把数据行映射为用户聚合。
        /// </summary>
        /// <param name="po">反向工程生成的用户 PO。</param>
        /// <returns>用户聚合实例。</returns>
        /// <exception cref="InvalidOperationException">user_id 列不是合法的 Guid 字符串时抛出。</exception>
        private static User MapToDomain(SysUser po)
        {
            if (!Guid.TryParse(po.UserId, out var userIdValue))
            {
                // 主键格式不兼容意味着该行无法映射为聚合，必须显式失败让运维定位，
                // 不能静默跳过或临时派生一个假主键
                throw new InvalidOperationException(
                    $"用户记录主键格式不兼容（user_id={po.UserId}），预期 32 位 Guid 字符串");
            }

            return new User(
                new UserId(userIdValue),
                po.UserName,
                po.PassWord,
                po.Role,
                // sys_user 表没有真实姓名列，聚合中以空串占位；如需展示应另查 user_profile
                string.Empty,
                po.EmployeeId ?? string.Empty,
                po.NickName,
                po.Status,
                po.LoginFailCount,
                po.CreateTime,
                po.UpdatedTime,
                po.LastLoginIp);
        }

        /// <summary>
        /// 把用户聚合映射为可持久化的 PO。
        /// </summary>
        /// <param name="user">用户聚合。</param>
        /// <returns>用户 PO。</returns>
        private static SysUser MapToPo(User user) => new()
        {
            UserId = ToStorageKey(user.Id),
            UserName = user.UserName,
            PassWord = user.PassWord,
            NickName = user.NickName,
            EmployeeId = user.EmployeeId,
            Role = user.Role,
            Status = (byte)user.Status,
            LoginFailCount = user.LoginFailCount,
            CreateTime = user.CreateTime,
            UpdatedTime = user.UpdatedTime,
            LastLoginIp = user.LastLoginIp
        };
    }
}
