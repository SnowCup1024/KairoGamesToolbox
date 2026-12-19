# Steam 游戏目录

[下载 JSON](https://raw.githubusercontent.com/SnowCup1024/KairoGamesToolbox/main/Catalog/games.json) · [定时任务与手动运行](https://github.com/SnowCup1024/KairoGamesToolbox/actions/workflows/steam-catalog.yml)

公开目录独立于工具箱版本。[生成器](update.py) 从 Steam 读取公开数据并应用[人工修正](overrides.json)，输出 [games.json](games.json)。采集无需 Steam 登录或密钥。工具箱读取目录和处理缓存的方式见[运行说明](../Docs/Runtime.md#启动和刷新)。

## 运行方式

| 任务 | GitHub Actions | 本地命令（仓库根目录） |
| --- | --- | --- |
| 从 Steam 采集并应用人工修正 | 每天北京时间 04:17 调度，或在 `main` 选择 Run workflow | `python Catalog/update.py` |
| 仅应用人工修正 | 向 `main` 推送对 `Catalog/overrides.json` 或 `Catalog/logo-paths.json` 的修改 | `python Catalog/update.py --apply-overrides` |

本地需要 Python 3.10 或更高版本，仅使用标准库。[工作流](../.github/workflows/steam-catalog.yml) 只在 `main` 上执行，用 GitHub 自带令牌写回变更的 `Catalog/games.json`。仓库规则须允许该工作流推送 `main`。

## 数据来源

按开发商 Kairosoft Co.,Ltd 分页读取 Steam 美国区公开游戏搜索结果，再向 IStoreBrowseService/GetItems 分批请求简体中文、英文和日文。用详情中的开发商交叉核对，允许第三方发行的合作作品。公开商店接口可能变动，数据范围不保证涵盖地区限定、下架或尚未公开的条目。

## 游戏名称人工修正

只在核实 Steam 译名有误后修改 [overrides.json](overrides.json)。以十进制 AppID 字符串为键，值为需要修正的语言和非空名称。每款游戏和每种语言各写一次。例如 `"2934180": {"schinese": "哆啦A梦的铜锣烧店物语"}` 只修正简体中文。不得直接编辑生成的 `games.json`，也不对整个目录做繁简转换。

- 生成器将人工值写入 `names`，把被替换的名称保存在 `steam_names`，其他字段沿用 Steam 数据。展示和排序使用 `names`，搜索和本地识别还匹配 `steam_names` 中的原名。
- AppID 2934180 的 Steam 简中原名使用了错误字形，修正期间不发布该原名作为别名。撤销这项修正时需重新采集 Steam 数据。
- 未匹配当前目录的 AppID 会在生成时给出警告。规则保留，其他游戏的修正继续生效。
- 撤销时删除对应语言，最后一项移除后删掉该 AppID，空规则文件保留 `{}`。
- 仅应用人工修正时需要已有的 `games.json`。生成器从 `steam_names` 还原已保存的原名，再应用现有规则。此操作不访问 Steam，不改变采集状态或确认时间。只有游戏内容变化才更新 `updated_at`。

## 徽标路径

Steam 的横幅与徽标可能使用不同的资源子目录。商店详情未给出徽标路径时，按 AppID 在 [logo-paths.json](logo-paths.json) 中维护已核实的相对路径。取 Steam 应用元数据 `common.library_assets_full.library_logo` 中的 `image2x` 或 `image`，优先简中，其次英文。在 Steam CDN 确认返回 PNG 后录入。采集时发现横幅带独立子目录且没有徽标记录，会输出核对提醒。

## JSON 格式 1

`games` 按数字 AppID 排序。名称默认来自 Steam 商店，按上述规则修正。游戏数据的语言与工具箱界面语言无关。

- `appid` 是游戏标识。三语名称在 `names` 下，键为 `schinese`、`english`、`japanese`。中文名仅移除与英文原名相同的括号后缀。Steam 可能对未翻译名称回退到原名。
- `description_zh_cn` 为简中请求返回的短简介，缺失时为 null。游戏支持的语言按 Steam 的 `elanguage` 和 `eadditionallanguage` 两套编号分别保存在 `supported_languages`、`additional_languages`。不混用两类编号，不保存 -1 占位值。
- `release.coming_soon` 区分计划与已发行。仅公开完整日期时提供 `timestamp`，采用 Steam 的 `steam_release_date` 原始 Unix 秒数，客户端按当地时区转换。计划日期可能调整，不承诺精确解锁时刻。若只公布季度、年份或待定，则时间戳为 null，保留展示类型 `display` 和可选文本 `message`。不得把占位时间显示成确定日期。
- `cover_url` 仅保存 Steam CDN 的 HTTPS 高清竖版封面地址。复用简体中文和英文详情请求，优先取简体中文的 `library_capsule_2x`，缺失或路径无效时用英文同规格资源。保留 Steam 的资源目录及版本参数。两者都不可用时记录警告，沿用同一 AppID 上次有效的地址，没有则为 null。
- `hero_url` 保存 Steam 库横幅的 HTTPS 地址。先查简体中文，再查英文，每种语言优先选 `library_hero_2x`，缺失时选 `library_hero`。保留资源子目录和版本参数。获取失败时沿用同一游戏上次的有效横幅地址。
- 可选的 `logo_url` 是独立的 Steam CDN 徽标地址，由生成器按 AppID 与已核实的相对路径合成。
- 仓库禁止存储游戏封面、横幅、徽标图片或其编码数据。采集器和工作流只处理元数据，不下载图片。目录不收录发行商、开发商、标签、价格或评价。

## 同步与异常

时间均为 UTC，精确到秒，取本次处理的开始时刻。`updated_at` 记录游戏内容最近一次变化。`sync.confirmed_at` 记录最近一次写入目录的成功确认。采集成功且内容不变时，距上次确认满 7 天才更新确认时间。失败后恢复会立即更新。

- `sync.status = failed` 表示采集异常。保留完整的上次目录和 `updated_at`，用 `failed_since` 记录首次失败。连续失败不重复提交，工作流仍报告失败。首次建库没有可用数据时直接失败，不发布空目录。
- 出现搜索缺页、旧 AppID 消失、详情不完整或关键字段异常时停止替换目录。若持续提示缺失，人工核对下架或地区限制后再决定是否删除旧条目。
- 工作流先尝试推送采集失败状态，再报告任务失败。调度中断、推送失败或人工规则格式错误时，线上 JSON 可能没有变化。排查时同时查看 Actions 运行记录和 `sync.confirmed_at`。
