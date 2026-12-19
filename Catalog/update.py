"""Refresh the public Kairosoft catalog. No account, API key or third-party packages."""
import json
import re
import sys
import time
from datetime import datetime, timezone, timedelta
from html.parser import HTMLParser
from pathlib import Path
from urllib.error import URLError
from urllib.parse import urlencode
from urllib.request import Request, urlopen

OUTPUT = Path(__file__).with_name("games.json")
OVERRIDES = OUTPUT.with_name("overrides.json")
DEVELOPER = "Kairosoft Co.,Ltd"
LANGUAGES = ("english", "schinese", "japanese")
SEARCH = "https://store.steampowered.com/search/results/"
DETAILS = "https://api.steampowered.com/IStoreBrowseService/GetItems/v1/"
COVER_ROOT = "https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/"
COVER_FILE = r"(?:[a-fA-F0-9]{40}/)?[a-zA-Z0-9_]+\.jpg"
HEARTBEAT = timedelta(days=7)


class SearchPage(HTMLParser):
    def __init__(self):
        super().__init__()
        self.ids = []

    def handle_starttag(self, tag, attrs):
        key = dict(attrs).get("data-ds-itemkey", "")
        if tag == "a" and re.fullmatch(r"App_[0-9]+", key):
            self.ids.append(int(key[4:]))


def fetch(url, **params):
    request = Request(url + "?" + urlencode(params), headers={
        "User-Agent": "KairoGamesToolbox-Catalog/1.0 (+https://github.com/SnowCup1024/KairoGamesToolbox)"
    })
    for attempt in range(3):
        try:
            with urlopen(request, timeout=25) as response:
                return json.load(response)
        except (URLError, TimeoutError, json.JSONDecodeError):
            if attempt == 2:
                raise
            time.sleep(5 * (attempt + 1))


def discover():
    ids = set()
    while True:
        result = fetch(SEARCH, developer=DEVELOPER, category1=998, start=len(ids),
                       count=100, infinite=1, l="english", cc="us")
        page = SearchPage()
        page.feed(result["results_html"])
        total = int(result["total_count"])
        previous = len(ids)
        ids.update(page.ids)
        if len(ids) <= previous or len(ids) > total:
            raise ValueError("Incomplete Steam search page")
        if len(ids) == total:
            return sorted(ids)


def details(ids, language):
    result = {}
    for start in range(0, len(ids), 80):
        batch = ids[start:start + 80]
        query = {
            "ids": [{"appid": appid} for appid in batch],
            "context": {"language": language, "country_code": "US"},
            "data_request": {"include_release": True, "include_basic_info": True,
                             "include_supported_languages": True} if language == "schinese" else {},
        }
        if language in ("schinese", "english"):
            query["data_request"]["include_assets"] = True
        items = fetch(DETAILS, input_json=json.dumps(query, separators=(",", ":")))["response"]["store_items"]
        for item in items:
            result[item["appid"]] = item
    if set(result) != set(ids):
        raise ValueError("Incomplete Steam details: " + language)
    return result


def display_name(name, english):
    suffix = re.search(r"[(（]([^()（）]*)[)）]$", name)
    if suffix and suffix.group(1).strip().casefold() == english.casefold():
        return name[:suffix.start()].strip() or name
    return name


def artwork_url(appid, localized, previous, fields):
    prefix = f"steam/apps/{appid}/"
    base = f"{COVER_ROOT}{appid}/"
    for lang in ("schinese", "english"):
        assets = localized[lang][appid].get("assets")
        if not isinstance(assets, dict):
            continue
        template = assets.get("asset_url_format")
        if not isinstance(template, str):
            continue
        if not re.fullmatch(re.escape(prefix + "${FILENAME}") + r"(?:\?t=\d+)?", template):
            continue
        for field in fields:
            filename = assets.get(field)
            if isinstance(filename, str) and re.fullmatch(COVER_FILE, filename):
                return base + filename + template.split("${FILENAME}")[1]
    print(f"::warning::No valid {fields[0]} metadata for AppID {appid}")
    if isinstance(previous, str) and re.fullmatch(re.escape(base) + COVER_FILE + r"(?:\?t=\d+)?", previous):
        return previous
    return None


def hero_url(appid, localized, previous):
    return artwork_url(appid, localized, previous, ("library_hero_2x", "library_hero"))


def game(appid, localized, previous):
    names = {lang: localized[lang][appid]["name"].strip() for lang in LANGUAGES}
    if not all(names.values()):
        raise ValueError(f"Missing title for {appid}")
    names["schinese"] = display_name(names["schinese"], names["english"])
    item = localized["schinese"][appid]
    info = item["basic_info"]
    if not any(dev["name"] == DEVELOPER for dev in info["developers"]):
        raise ValueError(f"Unexpected developer for {appid}")
    release = item["release"]
    upcoming = release.get("is_coming_soon", False)
    display = release.get("coming_soon_display", "unknown") if upcoming else "date_full"
    # A quarter/year can have an internal placeholder timestamp. Never publish it as an exact date.
    stamp = release.get("steam_release_date") if display == "date_full" else None
    if display == "date_full" and (not isinstance(stamp, int) or stamp <= 0):
        raise ValueError(f"Missing release timestamp for {appid}")
    return {
        "appid": appid, "names": names,
        "cover_url": artwork_url(appid, localized, previous.get("cover_url"), ("library_capsule_2x",)),
        "hero_url": hero_url(appid, localized, previous.get("hero_url")),
        "release": {"coming_soon": upcoming, "timestamp": stamp, "display": display,
                    "message": release.get("custom_release_date_message") or None},
        "description_zh_cn": info.get("short_description") or None,
        "supported_languages": sorted({entry["elanguage"] for entry in item["supported_languages"]
                                       if entry.get("supported") and entry["elanguage"] >= 0}),
        "additional_languages": sorted({entry["eadditionallanguage"] for entry in item["supported_languages"]
                                        if entry.get("supported") and entry.get("eadditionallanguage", -1) >= 0}),
    }


def refresh(previous):
    ids = discover()
    prior = {item["appid"]: item for item in previous}
    missing = prior.keys() - set(ids)
    if missing:
        raise ValueError(f"Previously listed AppIDs missing: {sorted(missing)}")
    localized = {language: details(ids, language) for language in LANGUAGES}
    return [game(appid, localized, prior.get(appid, {})) for appid in ids]


def apply_overrides(games, overrides):
    logos = json.loads(OUTPUT.with_name("logo-paths.json").read_text(encoding="utf-8"))
    for appid, path in logos.items():
        if not re.fullmatch(r"[1-9][0-9]*", appid) or not re.fullmatch(
                r"[a-f0-9]{40}/logo(?:_schinese)?(?:_2x)?\.png", path):
            raise ValueError(f"Invalid Steam logo path for {appid}")
    # Restore the latest Steam values before projecting the current manual rules.
    result = []
    unmatched = set(overrides)
    for game in games:
        item = game.copy()
        appid = str(game["appid"])
        item.pop("logo_url", None)
        if appid in logos:
            item["logo_url"] = f"{COVER_ROOT}{appid}/{logos[appid]}"
        elif re.search(r"/[a-f0-9]{40}/", game.get("hero_url") or ""):
            print(f"::warning::Check library_logo path for AppID {appid}")
        originals = game["names"] | item.pop("steam_names", {})
        source = {lang: originals[lang] for lang in LANGUAGES}
        manual = overrides.get(str(game["appid"]), {})
        if manual:
            unmatched.discard(str(game["appid"]))
            # 该作的简中字段实际是其他语种，不能作为简中搜索别名重新发布。
            aliases = {lang: source[lang] for lang in manual
                       if (game["appid"], lang) != (2934180, "schinese")}
            if aliases:
                item["steam_names"] = aliases
        item["names"] = source | manual
        result.append(item)
    for appid in sorted(unmatched):
        print(f"::warning file=Catalog/overrides.json::AppID {appid} 不在当前游戏目录中，未应用名称修正。")
    return result


def save(payload):
    temp = OUTPUT.with_suffix(".json.tmp")
    temp.write_text(json.dumps(payload, ensure_ascii=False, indent=2) + "\n", encoding="utf-8", newline="\n")
    temp.replace(OUTPUT)


def main():
    overrides = json.loads(OVERRIDES.read_text(encoding="utf-8"))
    if not isinstance(overrides, dict):
        raise ValueError("Expected an AppID to title mapping")
    for appid, titles in overrides.items():
        if (not re.fullmatch(r"[1-9][0-9]*", appid) or not isinstance(titles, dict) or not titles
                or any(lang not in LANGUAGES or not isinstance(title, str) or not title.strip()
                       for lang, title in titles.items())):
            raise ValueError(f"Invalid title override for {appid}")
    old = json.loads(OUTPUT.read_text(encoding="utf-8")) if OUTPUT.exists() else None
    now = datetime.now(timezone.utc).replace(microsecond=0)
    stamp = now.isoformat()
    if sys.argv[1:] == ["--apply-overrides"]:
        games = apply_overrides(old["games"], overrides)
        if games != old["games"]:
            save({**old, "games": games, "updated_at": stamp})
        return 0
    try:
        games = refresh(old["games"] if old else [])
    except Exception as error:
        print(f"Steam refresh failed: {type(error).__name__}: {error}", file=sys.stderr)
        if old and old["sync"]["status"] != "failed":
            old["sync"].update(status="failed", failed_since=stamp)
            save(old)
        return 1
    games = apply_overrides(games, overrides)
    changed = not old or old["games"] != games
    if changed or old["sync"]["status"] != "ok" or now - datetime.fromisoformat(old["sync"]["confirmed_at"]) >= HEARTBEAT:
        save({"schema_version": 1, "sync": {"status": "ok", "confirmed_at": stamp, "failed_since": None},
              "updated_at": stamp if changed else old["updated_at"], "games": games})
    print(f"Steam catalog: {len(games)} games")
    return 0


if __name__ == "__main__":
    sys.exit(main())
