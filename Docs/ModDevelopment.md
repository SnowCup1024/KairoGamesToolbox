# 模组维护与接入

返回 [贡献指南](../CONTRIBUTING.md)。

## 职责与目录

平台负责发现、展示、配置、通信和安装；游戏适配负责修改入口、生命周期、语义与计算。具体类型、倍率、上限和就绪条件由游戏决定。当前没有活动游戏模组。

在 Mods/Games/<稳定标识> 中建立 definition.json、build.json、Source、Payload 和 README。Core 自动发现一级游戏目录中的 definition.json 与 Payload 文件，无需修改项目注册列表。GameFolder 与目录名一致，AppID 唯一。归档不要放到 Games。

README 说明兼容构建、架构、Mono／IL2CPP 环境、功能语义、依赖与验证命令。框架按运行组件选择；不统一要求 AppData 单例或 IL2CPP 文件。

## 定义

definition.json 包含 appId、gameFolder、releaseDate、development、runtime、targets、files、features、logTemplates。runtime 包含 id、固定 HTTPS url 和 sha256；targets 声明用于识别兼容版本的文件，files 声明自有载荷路径与 SHA256。文件路径相对于安装目录，Payload 按同样结构存放。日期只表示发布日期，哈希表示内容。

每个 feature 包含稳定 id、四语言 names 和 descriptions、可选 logNames，以及 parameter：

| 字段 | 含义 |
| --- | --- |
| kind | Toggle、Number、Choice、Action |
| defaultValue | 关闭状态下的默认数值 |
| minimum / maximum / step | Number 的范围与步长，可用小数和负数 |
| choices | Choice 的允许值，例如 [2,7,125] |
| persist | 是否保存，Action 必须为 false |
| previousIds | 此功能接受的旧 ID，不能与其他现有 ID 或迁移别名冲突 |

Toggle 不强制附带倍率控件；Number 和 Choice 各自使用数值输入或选项控件；Action 使用按钮且不进入配置。当前数值契约为 decimal；单位与零值含义写入功能名称、说明。修改功能默认关闭。

## 协议与配置

共享源码位于 Shared，协议版本为 3。请求包含 Protocol、Action、RequestId，设置请求的 Features 是完整设置集合，每项为 Enabled 和 Value。status 读取状态，set 更新设置，execute 单独执行 FeatureId，并携带目标 Session。响应包含协议、AppID、Directory、Session、Ready、Features、Error 和原 RequestId。

游戏适配在正确线程执行，验证功能类型、状态、会话与请求，使用 RequestId 去重一次性操作，过期请求不执行。平台不自动重试一次性操作。共享 ValidateState 校验设置集合与参数；处理器接收请求不等于游戏对象就绪。离页取消，迟到响应不覆盖当前页面。

配置 schema 2 保存 Enabled／Value。读取 schema 1 时将 Multiplier 迁移到 Value；previousIds 支持改名；新功能使用默认值，已删除功能忽略，超出新规则的设置回退并返回提示。不将动作或 persist=false 的设置保存或启动重放。保存使用临时文件替换，失败保留旧文件。

## 构建

build.json 示例：

```json
{
  "projects": ["Source/Plugin.csproj"],
  "validator": "Source/Validate.ps1",
  "artifacts": [
    { "project": "Source/Plugin.csproj", "file": "Plugin.dll", "path": "BepInEx/plugins/Plugin/Plugin.dll" }
  ]
}
```

项目路径和 validator 相对游戏适配目录，artifact.file 相对对应项目的 TargetPath 所在目录。支持多个项目和载荷，不固定目标框架或 DLL 名称。

```powershell
./Scripts/BuildGameMod.ps1 -GameFolder <标识> -GameDirectory <游戏目录> -RuntimeDirectory <组件目录>
```

验证脚本接受 Phase（BeforeBuild／AfterBuild）、GameDirectory、RuntimeDirectory、DefinitionPath；失败抛出异常。根据游戏需要核对静态签名与构建结果。公共脚本验证目标指纹、编译项目、调用验证入口，再复制声明的产物并更新哈希，不部署或启动游戏。测试夹具可通过 DefinitionsRoot 指定独立适配目录。

## 验收与维护

验证依次覆盖定义、编译、签名、参数与配置、通信及实际游戏行为；根据修改选择层级。安装校验目标与载荷，使用暂存与失败回退；卸载只处理安装记录中的文件，不删除存档、配置或未知插件。安装记录缺失时不猜测旧文件归属。

已授权测试目录可通过事务安装入口部署。真实行为检查覆盖启停、读档、首次生效、边界和重启保存；未验证层级如实报告。平台构建使用内嵌自有载荷，不要求商业游戏；插件修改须重新编译载荷，不能只改源码。
