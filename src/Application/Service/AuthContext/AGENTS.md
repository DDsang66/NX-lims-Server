# Application/Service/AuthContext — 认证用例编排

> 本文件是该目录的**协作入口文档**。读完即可掌握：本服务的职责边界、5 个用例方法的契约、
> 提交时机与工作单元的职责划分、错误码映射、密码明文约束、修改日志与未来优化方向。
>
> 最后更新：注入 `IUnitOfWork`，提交权从仓储收敛到应用层。

---

## 1. 目录定位

`AuthContext` 是按聚合划分的应用服务目录（与 `TerminalContext`、`DataSheetContext` 同构）。
本目录只放**用例编排**：串流程、翻译错误码、组装响应、控制提交时机；业务规则一律委托领域与端口。

命名用 `AuthContext` 而非 `UserService`，避免与 src 外历史目录 `Application\Services\UserService` 混淆。

---

## 2. 类职责

### `AuthAppService`

- 命名空间：`NX_lims_Softlines_Command_System.src.Application.Service.AuthContext`
- 声明：`public sealed class AuthAppService : IScopedDependency`
- 生命周期：**Scoped**（由 `AddAutoRegister` 依据标记接口自动注册，无需手写 `Program.cs`）
- 依赖：`IUserRepository`、`IPasswordHasher`、`ITokenService`、`IUnitOfWork`、`ILogger<AuthAppService>`
- 硬约束：**不得**直接拼 SQL、**不得**直接构造 JWT、**不得**把明文密码写入日志

---

## 3. 职责划分：仓储不提交，应用层统一提交

| 层 | 职责 |
|---|---|
| `UserRepository` | 只把聚合状态映射为 PO 并修改 EF 变更跟踪器，**不调用 `SaveChangesAsync`** |
| `AuthAppService` | 在每个用例成功路径上**显式调用一次** `_unitOfWork.SaveChangesAsync(ct)` |

这与项目既有写法一致（参考 `src\Application\EventHandler\DataSheetApprovedEventHandler.cs:18/28/71`）。

### 3.1 各用例的提交时机

| 方法 | 提交位置 |
|---|---|
| `LoginAsync`（成功分支） | `ResetLoginFailureAsync` 之后 |
| `RegisterAsync` | `AddAsync` 之后 |
| `AdminResetAsync` | `UpdatePasswordAsync` 之后 |
| `ChangePasswordAsync` | `UpdatePasswordAsync` 之后 |

### 3.2 唯一例外：登录失败计数不经过工作单元

`LoginAsync` 的失败分支调用 `RegisterLoginFailureAsync`，其实现用 `ExecuteUpdateAsync`，
**立即落库、不走变更跟踪器**。原因有两点：

1. **并发安全**：必须由数据库端单条 `UPDATE` 完成「自增 + 锁定判定」，否则并发登录会丢计数、可绕过锁定阈值；
2. **该分支随后立即抛 `AuthException`**，如果依赖工作单元提交，异常会让提交永远走不到，失败计数就白记了。

因此该分支**不调用** `SaveChangesAsync`，代码中有注释说明，避免后来者误判为漏提交。

---

## 4. 方法契约

| 方法 | 入参 | 返回 | 抛出的 `AuthException` |
|---|---|---|---|
| `LoginAsync(LoginRequestDto, string? lastLoginIp, CancellationToken)` | 登录请求 + 来源 IP | `LoginResponseDto` | `AUTH_001`（账号/密码错误，含账号不存在）、`AUTH_002`（已锁定） |
| `RefreshAsync(RefreshTokenRequestDto, CancellationToken)` | 刷新令牌 | `LoginResponseDto` | `AUTH_006`、`AUTH_002` |
| `RegisterAsync(RegisterRequestDto, CancellationToken)` | 注册请求 | `Task` | `AUTH_004`（账号已存在）、`AUTH_005`（强度不足/账号为空） |
| `AdminResetAsync(AdminResetPasswordRequestDto, CancellationToken)` | 目标用户标识 | `AdminResetPasswordResponseDto` | `AUTH_003`（用户不存在） |
| `ChangePasswordAsync(ChangePasswordRequestDto, CancellationToken)` | 改密请求 | `Task` | `AUTH_003`、`AUTH_007`、`AUTH_008`、`AUTH_005` |

### 4.1 `LoginAsync` 的判定顺序（不可调换）

1. 账号/密码为空 → `AUTH_001`（不提示「账号为空」，防枚举）。
2. 用户不存在 → `AUTH_001`（同样不区分，防枚举）。
3. `!IsEnabled` → `AUTH_002`。
4. 密码校验失败 → `RegisterLoginFailureAsync` 原子自增；达阈值记告警日志；**统一**抛 `AUTH_001`。
5. 校验成功 → `ResetLoginFailureAsync` → 提交 → `IssueTokens` 签发。

### 4.2 `RefreshAsync` 的关键取舍

角色与启用状态**一律回库读取**，不采信刷新令牌内的旧值。
原因是角色可能在两次刷新之间被管理员变更，若沿用令牌旧值会造成权限滞留。

### 4.3 临时密码生成规则

`GenerateTemporaryPassword()` 使用 `RandomNumberGenerator`（密码学安全随机源），16 位，
先保证「大写 / 小写 / 数字 / 符号」四类各出现一次以满足 `PasswordPolicy`，再 Fisher-Yates 打乱顺序；
字符集剔除 `I/O/l/0/1` 等易混淆字符，降低人工转述出错概率。

---

## 5. 错误码与 HTTP 映射

映射由控制器 `UserAuthController.ToProblem` 完成（本层只负责抛带码异常）：

| Code | HTTP |
|---|---|
| `AUTH_001` / `AUTH_006` | 401 |
| `AUTH_002` | 403 |
| `AUTH_003` | 404 |
| `AUTH_004` | 409 |
| `AUTH_005` / `AUTH_007` / `AUTH_008` | 400 |

---

## 6. 修改日志

| 变更 | 说明 |
|---|---|
| 新建本目录与服务 | 落地登录、刷新、注册、管理员重置、自助改密 5 个用例；错误码集中在 `AuthErrorCode` |
| 注入 `IUnitOfWork` | 仓储移除 `SaveChangesAsync` 后，本服务在 4 个成功路径显式提交；登录失败分支保持 `ExecuteUpdateAsync` 立即落库的例外 |

---

## 7. 未来优化方向

1. **事务边界**：目前无多步写入，未使用 `BeginTransactionAsync`。若将来把「失败计数 + 审计写入」放进同一事务，需评估 `ExecuteUpdateAsync` 无法随事务回滚的问题（可考虑给 `sys_user` 加 `rowversion` 并改回乐观锁读改写）。
2. **刷新令牌轮换与单次使用**：当前刷新令牌在有效期内可重复使用，无黑名单；若要支持「改密后旧令牌立即失效」，需引入令牌版本号或黑名单存储。
3. **强制改密闭环**：`must_change_password` 列已由 SQL 脚本提供，但本轮不读写；接入后需在 `LoginResponseDto` 增加标记并在控制器强制拦截其他业务接口。
4. **重置操作审计落库**：当前只写 `ILogger`，后续审计模块应把「谁在何时重置了谁、原因」写入独立表。
5. **注册端点权限**：当前开放注册，若业务要求收紧，可在控制器加 `[Authorize(Roles = UserRoles.Admin)]`。
