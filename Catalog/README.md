# Steam 游戏目录

[下载 JSON](https://raw.githubusercontent.com/SnowCup1024/KairoGamesToolbox/main/Catalog/games.json) · [定时任务与手动运行](https://github.com/SnowCup1024/KairoGamesToolbox/actions/workflows/steam-catalog.yml)

目录独立于工具箱版本。从 main 分支运行，每天北京时间 04:17 调度，也可在 Actions 中选择 Run workflow。使用 GitHub 自带的令牌写回 `Catalog/games.json`，无需 Steam 登录或密钥。仓库规则须允许该工作流推送 main。手动生成使用 Python 3.10 或更高版本执行 `python Catalog/update.py`，仅依赖标准库。

## 数据来源

按开发商 Kairosoft Co.,Ltd 分页读取 Steam 美国区公开游戏搜索结果，再向 IStoreBrowseService/GetItems 分批请求简体中文、英文和日文。用详情中的开发商交叉核对，允许第三方发行的合作作品。公开商店接口可能变动，数据范围不保证涵盖地区限定、下架或尚未公开的条目。

## 游戏名称人工修正

只在核实 Steam 译名有误后修改 [overrides.json](overrides.json)。以十进制 AppID 字符串为键，值为需要修正的语言和非空名称。每款游戏和每种语言各写一次。例如 `"2934180": {"schinese": "哆啦A梦的铜锣烧店物语"}` 只修正简体中文。不得直接编辑生成的 `games.json`，也不对整个目录做繁简转换。

- 每次采集读取上述三种语言。命中规则的字段将去除英文后缀后的 Steam 名称保存在该游戏的 `steam_names`，将人工值写入 `names`。其他字段沿用 Steam 数据。展示和排序使用 `names`，搜索还匹配 `steam_names` 中的原名。
- AppID 2934180 的 Steam 简中原名使用了错误字形，修正期间不发布该原名作为别名。撤销这项修正时需重新采集 Steam 数据。
- 未匹配当前目录的 AppID 会在生成时给出警告。规则保留，其他游戏的修正继续生效。
- 撤销时删除对应语言，最后一项移除后删掉该 AppID，空规则文件保留 `{}`。生成器先恢复最新的 Steam 名称再应用剩余规则。
- 向 main 推送规则文件会触发重新生成，无需访问 Steam。本地可运行 `python Catalog/update.py --apply-overrides`。仅当目录变化时更新 `updated_at`，保留原有采集状态和确认时间。自动任务只写回目录，不修改人工规则。

## JSON 格式 1

`games` 按数字 AppID 排序。名称默认来自 Steam 商店，按上述规则修正。游戏数据的语言与工具箱界面语言无关。

- `appid` 是游戏标识。三语名称在 `names` 下，键为 `schinese`、`english`、`japanese`。中文名仅移除与英文原名相同的括号后缀。Steam 可能对未翻译名称回退到原名。
- `description_zh_cn` 为简中请求返回的短简介，缺失时为 null。游戏支持的语言按 Steam 的 `elanguage` 和 `eadditionallanguage` 两套编号分别保存在 `supported_languages`、`additional_languages`。不混用两类编号，不保存 -1 占位值。
- `release.coming_soon` 区分计划与已发行。仅公开完整日期时提供 `timestamp`，采用 Steam 的 `steam_release_date` 原始 Unix 秒数，客户端按当地时区转换。计划日期可能调整，不承诺精确解锁时刻。若只公布季度、年份或待定，则时间戳为 null，保留展示类型 `display` 和可选文本 `message`。不得把占位时间显示成确定日期。
- `cover_url` 仅保存 Steam CDN 的 HTTPS 高清竖版封面地址。复用简体中文和英文详情请求，优先取简体中文的 `library_capsule_2x`，缺失或路径无效时用英文同规格资源。保留 Steam 的资源目录及版本参数。两者都不可用时记录警告，沿用同一 AppID 上次有效的地址，没有则为 null。
- 仓库禁止存储游戏封面图片或其编码数据。采集器和工作流只处理元数据，不下载图片。目录不收录发行商、开发商、标签、价格或评价。

## 同步与异常

`updated_at` 只在游戏内容变化时更新。时间均为 UTC，取采集开始时刻。`sync.confirmed_at` 记录最近一次发布的成功确认。内容不变时每 7 天更新一次确认时间，避免每天提交。失败后恢复会立即更新。

- `sync.status = failed` 表示采集异常。保留完整的上次目录和 `updated_at`，用 `failed_since` 记录首次失败。连续失败不重复提交，工作流仍报告失败。首次建库没有可用数据时直接失败，不发布空目录。
- 出现搜索缺页、旧 AppID 消失、详情不完整或关键字段异常时停止替换目录。若持续提示缺失，人工核对下架或地区限制后再决定是否删除旧条目。
- 工具箱将明确失败与超过 10 天未确认视为两种异常，分别提示采集失败和目录过期。调度中断或推送失败时 JSON 无法自行写入失败标识。客户端网络不可用应单独提示并继续使用缓存。
