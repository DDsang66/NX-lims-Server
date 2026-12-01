# Infrastructure/Data/Repository/UserRepos — 用户持久化适配器

> 本文件是该目录的**协作入口文档**。读完即可掌握：实现基于什么模型、每个方法的语义、
> PO 与聚合的双向映射规则、原子失败计数的实现方式、修改日志与未来优化方向。
>
> 最后更新：`RegisterLoginFailureAsync` 由原生 SQL 改为 LINQ（`ExecuteUpdateAsync`）。

---

## 1. 目录定位

实现 `src\Domain\Contract\Repository\IUserRepository` 端口，数据访问基于反向工程生成的
`src\Infrastructure\Data\Persistence\SysUser`（映射表 `dbo.sys_user`）。

| 项 | 说明 |
|---|---|
| 实现类 | `UserRepository`（`IScopedDependency` + `IUserRepository`） |
| 依赖 | `dbContext`（Scoped，与仓储生命周期一致） |
| 表 | `dbo.sys_user`（DDL 见 `src\Infrastructure\Data\Scripts\CreateSysUserTable.sql`） |
| 注册 | 标记接口自动扫描，无需改 `Program.cs` |

---

## 2. 方法契约与实现语义

| 方法 | 实现要点 |
|---|---|
| `FindByUserNameAsync` | `AsNoTracking().FirstOrDefaultAsync(x => x.UserName == userName)` |
| `GetByIdAsync` | 主键转 32 位十六进制后按 `user_id` 查 |
| `FindByIdentifierAsync` | 三字段 `OR` 命中，`OrderBy` 保证**账号优先、其次工号、最后昵称** |
| `ExistsByUserNameAsync` | `AnyAsync` |
| `AddAsync` | `MapToPo` → `SysUsers.AddAsync` |
| `UpdatePasswordAsync` | 先按主键取出 PO，**不存在则抛 `InvalidOperationException`**；只改 `pass_word` 与 `updated_time` |
| `UpdateAsync` | 按主键取出 PO 后整体覆盖（主键与审计四列除外），不存在则抛异常 |
| `ResetLoginFailureAsync` | 取出 PO 后把 `login_fail_count` 置 0、刷新 `updated_time` 与 `last_login_ip`；记录不存在抛异常 |
| `RegisterLoginFailureAsync` | **LINQ + `ExecuteUpdateAsync`**，见 2.3 |

> 注意：除 `RegisterLoginFailureAsync` 外，其余写方法只修改 PO 状态、**不调用 `SaveChangesAsync`**，
> 提交由调用方（应用服务 / 工作单元）统一完成。`ExecuteUpdateAsync` 是立即执行的例外，
> 因为原子计数必须一次性落库，不能拆成「读—改—提交」。

### 2.1 主键转换

- 聚合 `UserId` 是 `Guid` 值对象，`SysUser.UserId` 是 `string`（32 位十六进制）。
- 写：`ToStorageKey(id)` = `id.Value.ToString("N")`。
- 读：`Guid.TryParse`；失败抛 `InvalidOperationException` 并带上原值，**不派生假主键、不静默跳过**。

### 2.2 PO ↔ 聚合映射

- `MapToDomain(SysUser)`：构造 `User` 聚合。其中 `RealName` 传 `string.Empty`（`sys_user` 表无该列）。
- `MapToPo(User)`：供 `AddAsync` 使用。
- `UpdateAsync` 手工逐字段赋值：PO 是反向工程产物、没有领域语义，整体覆盖比逐字段 diff 更直观。

### 2.3 为什么失败计数必须原子（且用 LINQ 实现）

若写成「查出来 +1 再 `SaveChanges`」，并发登录会互相覆盖计数，
攻击者可用并发请求把失败次数压住，从而**绕过 5 次连续失败锁定阈值**。

当前实现用 EF 的 `ExecuteUpdateAsync`，在数据库端以单条 `UPDATE` 完成「自增 + 锁定判定」：

```csharp
var affected = await _dbContext.SysUsers
    .Where(x => x.UserId == storageKey)
    .ExecuteUpdateAsync(
        setters => setters
            .SetProperty(x => x.LoginFailCount, x => x.LoginFailCount + 1)
            .SetProperty(x => x.Status, x => (byte)(x.LoginFailCount + 1 >= lockThreshold ? 0 : x.Status))
            .SetProperty(x => x.UpdatedTime, now),
        ct);
```

要点：

- **同一 UPDATE 内各 `SetProperty` 都基于更新前的旧值**，所以阈值判断写「旧值 + 1」，与手写 SQL 语义一致。
- `Status` 是 `byte`，三元表达式需显式 `(byte)` 转换，否则类型推断失败。
- 表定义 `login_fail_count INT NOT NULL DEFAULT 0`，因此**不需要 `ISNULL` 等价处理**。
- 阈值由参数 `lockThreshold` 传入（调用方传 `UserLoginPolicy.LockThreshold`），**不硬编码 5**。

### 2.4 两次往返的取舍（重要）

`ExecuteUpdateAsync` **不提供 `OUTPUT` 等价物**，无法在同一语句内回读累计失败次数，因此实现是：

1. `ExecuteUpdateAsync` 完成自增与锁定（原子、立即落库）；
2. 再 `SELECT login_fail_count` 取回最新值作为返回值。

由此带来的可接受偏差：两次往返之间若有并发写入，返回值可能**略大于本请求的实际累计值**，
只会让调用方的「已锁定」告警日志多记一次。**锁定本身不受影响**——它在第 1 步的 UPDATE 内原子完成。

---

## 3. 已知边界

- `sys_user` 的审计四列（`must_change_password`、`password_reset_at`、`reset_by`、`reset_reason`）
  当前**不参与读写**，`UpdateAsync` 也刻意不覆盖它们，保持库中原值。
- 若库中存在非 Guid 格式的历史 `user_id`，读取时会抛 `InvalidOperationException`。这是刻意设计：
  静默派生假主键会导致后续按主键回写时永远匹配不到原记录。

---

## 4. 修改日志

| 变更 | 说明 |
|---|---|
| 新建骨架 | 注入 `dbContext`，8 个方法先抛 `NotImplementedException` |
| 完成实现 | 基于 `SysUser` / `dbContext.SysUsers` 实现全部方法；主键 Guid ↔ 32 位十六进制转换集中在 `ToStorageKey`；新增 `MapToDomain` / `MapToPo` |
| `RegisterLoginFailureAsync` 改为 LINQ | 原生 SQL（`Database.SqlQuery<int>` + `OUTPUT ... AS Value`）改为 `ExecuteUpdateAsync`，消除手写 SQL；并发安全语义不变，代价是回读累计值需要第二次查询 |

---

## 5. 未来优化方向

1. **`RegisterLoginFailureAsync` 的返回值可再简化**：若把契约改为「只返回影响行数 / bool」，即可省掉第二次查询；
   但需同步调整 `IUserRepository` 签名与 `AuthAppService` 中基于失败次数的告警判定逻辑。
2. **其它写方法可考虑统一用 `ExecuteUpdateAsync`**：`UpdatePasswordAsync`、`ResetLoginFailureAsync` 目前是「先查再改」，
   改用 `ExecuteUpdateAsync` 可省掉一次往返，但需先确认与项目工作单元（`UnitOfWork`）的提交边界不冲突。
3. **`FindByIdentifierAsync` 的三字段 `OR`** 会走索引扫描，数据量增大后建议拆成三次带索引的查询或引入计算列。
4. **缺集成测试**：工作区暂无测试项目；建议覆盖失败计数原子性、锁定阈值边界、主键序列化往返、`RealName` 空串占位。
5. **`UpdateAsync` 为全字段覆盖**，将来若存在多端并发编辑同一用户，需要引入并发令牌（`rowversion`）。
6. **`RealName` 无处可取**：如需展示真实姓名，应另查 `user_profile` 或给 `sys_user` 加列后重新反向工程。
