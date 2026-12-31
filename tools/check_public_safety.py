#!/usr/bin/env python3
"""Checks that nothing private is about to reach the public repository. Standard library only.

  python tools/check_public_safety.py                      staged files (run before every commit)
  python tools/check_public_safety.py --since origin/main  every version added by the branch (before a push)
  python tools/check_public_safety.py --all                tracked and untracked files in the working tree
  python tools/check_public_safety.py --text FILE          a PR body or report before posting it
  python tools/check_public_safety.py --install-hook       stop every commit and push that fails, on this computer
  python tools/check_public_safety.py --push               what a push would add, as the pre-push hook of git tells it

Limits: tables, planning documents and the longer sentences of the web prototype are compared. A short phrase that
exists nowhere but in the prototype is not found, and neither is a solution told in ordinary words, so people read
every public text as well.

Findings name the file and the kind of problem, never the private text itself.
Exit codes: 0 pass, 1 problem found, 2 the check could not run.
"""
import argparse
import csv
import hashlib
import io
import os
import re
import subprocess
import sys

# CSV files that may be public: synthetic data only.
PUBLIC_CSV = ("Assets/_Soulstake/Data/VisualNovel/Sample/", "Assets/_Soulstake/Data/Investigation/Sample/",
              "Assets/_Soulstake/Tests/")
# Pictures and sounds that may be public: test shapes made for this repository, and package files.
PUBLIC_MEDIA = ("Assets/_Soulstake/Data/VisualNovel/Sample/", "Assets/_Soulstake/Data/Investigation/Sample/",
                "Assets/_Soulstake/Art/VisualNovel/Temporary/", "Assets/_Soulstake/Art/Investigation/Temporary/",
                "Assets/_Soulstake/Audio/VisualNovel/Temporary/",
                "Assets/TextMesh Pro/")
PRIVATE_PATH = re.compile(r"(^|/)(_private|_LocalOnly)(/|\.meta$|$)|(^|/)(\.mcp\.json|\.env(\.(?!example$)[\w.]+)?)$", re.I)
DOCUMENT = re.compile(r"\.(xlsx?|xlsm|ods|pdf|docx?|hwpx?|pptx?|html?)(\.meta)?$", re.I)
TABLE = re.compile(r"\.(csv|tsv)$", re.I)
SHIPPED_FOLDER = re.compile(r"^Assets/(.*/)?(StreamingAssets|Resources)/", re.I)
SHIPPED_DATA = re.compile(r"\.(csv|tsv|json|txt|xml|ya?ml|bytes|asset|db|sqlite)$", re.I)
SHIPPED_ALLOWED = ("Assets/TextMesh Pro/Resources/",)
LFS_TYPE = re.compile(r"\.(psd|psb|png|jpe?g|tga|tiff?|exr|wav|mp3|ogg|aiff?|flac|mp4|mov|webm)$", re.I)
# Known binary types that people check by eye or ear. Any other unreadable file is a finding.
BINARY = re.compile(LFS_TYPE.pattern[:-1] + r"|\.(otf|ttf|ttc|ico|dll)$", re.I)
ARCHIVE = re.compile(r"\.(zip|7z|rar|gz|tgz|tar|unitypackage)$", re.I)
# Output of the scenario validator holds private IDs and belongs in _private/reports.
# Table names may contain spaces, and findings about a whole table have no row.
VALIDATOR_LOG = re.compile(r"\[(Error|Warning|Info)\] [a-z]+\.[a-z._]+ \| [^|\n]+( 행 \d+)?( \||$)", re.M)
CREDENTIAL = re.compile(
    r"gh[pousr]_[A-Za-z0-9]{30}|github_pat_[A-Za-z0-9_]{30}|\bsk-[A-Za-z0-9_-]{24}|\bAKIA[0-9A-Z]{16}\b|-----BEGIN [A-Z ]*PRIVATE KEY")
PERSONAL_PATH = re.compile(r"[A-Za-z]:[\\/]+Users[\\/]+\w|(?<![\w.])(/[a-z])?/(Users|home)/\w+/")
# Words of the public command dictionary and engine that also occur as private IDs.
GENERIC = set("""show hide expr move flip dim bg cg cg_off screen shake bgm sfx say choice jump wait
    cut fade wipe noise shutter fadein fadeout flash on off stop normal thought news sound poem caption
    nar id ko name_string_id default_slot 악령 포엠""".split())


# Investigation tables of one chapter: columns that must exist, and what each private column holds.
#   text: sentences, also compared one by one    name: names and IDs, compared whole
# Place, memo and rebuttal IDs are too short to compare alone. Their combinations are compared in secret_pairs().
INVESTIGATION = {
    "Scenario": ({"scene", "text", "memo"}, {"scene": "name", "text": "name", "memo": "text"}),
    "String": ({"id", "ko"}, {"id": "name", "ko": "text"}),
    "Character": ({"id"}, {"id": "name"}),
    "장면표": ({"scene"}, {"scene": "name"}),
    "호출표": ({"행동", "키", "장면 순서 및 조건식"}, {}),
    "연출표": ({"scene", "연출 지시"}, {"연출 지시": "text"}),
    "장소": ({"장소 ID", "장소", "인접 칸"}, {"장소": "name"}),
    "인물": ({"인물 키", "표시 이름", "성격"}, {"인물 키": "name", "표시 이름": "name", "성격": "text"}),
    "조사점": ({"장소", "번호", "대상", "메모"}, {"대상": "text"}),
    "메모": ({"ID", "내용", "필요 메모", "선행 모순"}, {"내용": "text"}),
    "모순": ({"주장", "반증", "장면 장소", "반박 후 장면"}, {}),
    "반론": ({"반론 ID", "단계", "대상", "발언", "제출 메모", "지원"}, {"발언": "text"}),
    "악령 대사": ({"이름 공개 전", "이름 공개 후"}, {"이름 공개 전": "text", "이름 공개 후": "text"}),
    "규칙": ({"키", "값"}, {}),
}
# Interface words of the public specification that a private line happens to contain. Each one may stand in one
# constant of one file and nowhere else, this file included, which is why only its SHA-256 is written here.
INTERFACE_TEXT = {
    ("Assets/_Soulstake/Scripts/Investigation/Runtime/View/InvestigationText.cs", "NothingToRecall"):
        "dd3862e9842ac4c2c0fd86abd7c6f414611006a4b1f5a4e294dab62e6981f52e",
    ("Assets/_Soulstake/Scripts/Investigation/Runtime/View/InvestigationText.cs", "Concede"):
        "744cd48e8029d2716a993868f642b7efd9584e9b33a7957a7cec64ec960c22dd",
}
# IDs of one secret pair this close together count as the pair itself.
PAIR_DISTANCE = 120
# This many real roads in one file count as a copy of the map.
ROADS_IN_A_MAP = 3
# This many rebuttals one after the other in their real order count as the course of the last argument.
REBUTTALS_IN_ORDER = 3
# Place IDs up to this far apart belong to one list. A list of exactly the places of the solution gives it away.
LIST_DISTANCES = (40, PAIR_DISTANCE)
# A sentence of the web prototype has at least this many characters. Shorter ones are mostly words of the interface.
PROTOTYPE_SENTENCE = 15


class CheckError(Exception):
    pass


def git(root, *args, data=None):
    result = subprocess.run(["git", "-c", "core.quotepath=off", *args], cwd=root, input=data, capture_output=True)
    if result.returncode != 0:
        raise CheckError("git " + args[0] + ": " + result.stderr.decode("utf-8", "replace").strip())
    return result.stdout


def names(raw):
    return [n for n in raw.decode("utf-8", "replace").split("\0") if n]


def decode(data):
    """Text of a file, or None when it cannot be read as text. Spreadsheet exports may be UTF-16 or CP949."""
    if data[:2] in (b"\xff\xfe", b"\xfe\xff"):
        return data.decode("utf-16", "replace")
    if b"\0" in data:
        return None
    for encoding in ("utf-8-sig", "cp949"):
        try:
            return data.decode(encoding)
        except UnicodeDecodeError:
            pass
    return None


def squeeze(text):
    """Drops line breaks, spaces, quotes and escapes, so wrapped or quoted sentences still match."""
    return re.sub(r"\\[nrt]|[\s\"\\]+", "", text)


def private_words(root):
    """Dialogue, names and IDs of the local source tables, or None when this computer has no originals."""
    folder = os.path.join(root, "_private", "scenario")
    if not os.path.isdir(folder):
        return None
    required = {"Scenario": {"scene", "target", "text", "memo"}, "String": {"id", "ko"}, "Character": {"id"}}
    found = set()
    words = set()
    for file in os.listdir(folder):
        # Also reads repeated downloads such as "x - String (1).csv".
        table = re.search(r"(?:^|- )(Scenario|String|Character)(?: ?\(\d+\)| - [^-]+)?\.csv$", file)
        if not table:
            continue
        with open(os.path.join(folder, file), "rb") as f:
            text = decode(f.read())
        rows = list(csv.DictReader(io.StringIO(text or "", newline="")))
        if not rows or not required[table[1]] <= set(rows[0]):
            raise CheckError(f"비공개 원본 {table[1]} 표를 읽을 수 없어 대조하지 못했습니다.")
        found.add(table[1])
        for row in rows:
            for column, cell in row.items():
                if not isinstance(cell, str):
                    continue
                if table[1] == "Scenario" and column not in ("scene", "target", "speaker", "text", "memo"):
                    continue
                cell = cell.strip()
                # Short memos are ordinary direction terms that public text also uses.
                if column != "memo" or len(cell) >= 6:
                    words.add(cell)
                words.update(line.strip() for line in cell.splitlines() if len(line.strip()) >= 6)
    if found != set(required):
        raise CheckError("비공개 원본 폴더에 없는 표: " + ", ".join(sorted(set(required) - found)))
    return {w for w in words if len(w) >= 2 and w not in GENERIC and not w.isdigit()}


def read_investigation(root):
    """{chapter: {table: rows}} of every local investigation chapter. An incomplete chapter is an error."""
    base = os.path.join(root, "_private", "investigation")
    chapters = {}
    for chapter in sorted(os.listdir(base)) if os.path.isdir(base) else ():
        if not os.path.isdir(os.path.join(base, chapter)):
            continue
        folder = os.path.join(base, chapter, "CSV")
        files = os.listdir(folder) if os.path.isdir(folder) else []
        tables = chapters[chapter] = {}
        for table, (required, _) in INVESTIGATION.items():
            rows = []
            for file in files:
                # Also reads repeated downloads such as "String (1).csv".
                if re.fullmatch(r"(?:.* - )?" + re.escape(table) + r"(?: ?\(\d+\))?\.csv", file):
                    with open(os.path.join(folder, file), "rb") as f:
                        text = decode(f.read())
                    read = list(csv.DictReader(io.StringIO(text or "", newline="")))
                    if not read or not required <= set(read[0]):
                        raise CheckError(f"비공개 수사 원본 {table} 표를 읽을 수 없어 대조하지 못했습니다.")
                    rows += read
            if not rows:
                raise CheckError(f"비공개 수사 원본 폴더에 없는 표: {table}")
            tables[table] = rows
    return chapters


def sentences(cell, shortest):
    """The whole cell, its lines and its sentences, without parts so short that ordinary text has them too."""
    parts = [cell, *cell.splitlines(), *re.split(r"(?<=[.?!…])\s+", cell)]
    parts = {p.strip().rstrip(".") for p in parts}
    return {p for p in parts if len(squeeze(p)) >= shortest}


def investigation_words(chapters):
    words = set()
    for tables in chapters.values():
        for table, (_, columns) in INVESTIGATION.items():
            for row in tables[table]:
                for column, kind in columns.items():
                    cell = (row.get(column) or "").strip()
                    if kind == "text" and not (table == "String" and (row["id"] or "").startswith("name_")):
                        words |= sentences(cell, 5)
                    elif len(cell) >= 2 and cell not in GENERIC and not cell.isdigit():
                        words.add(cell)
    return words


def document_lines(root):
    """Long Korean lines of the planning documents kept next to the investigation tables."""
    lines = set()
    for folder, _, files in os.walk(os.path.join(root, "_private", "investigation")):
        for file in files:
            if file.lower().endswith((".txt", ".md")):
                with open(os.path.join(folder, file), "rb") as f:
                    for line in (decode(f.read()) or "").splitlines():
                        if len(squeeze(line)) >= 30 and re.search("[가-힣]", line):
                            lines.add(line.strip())
    return lines


def prototype_lines(root):
    """Longer Korean sentences of the web prototypes: string literals and texts between tags."""
    lines = set()
    for folder, _, files in os.walk(os.path.join(root, "_private", "investigation")):
        for file in files:
            if file.lower().endswith((".html", ".htm")):
                with open(os.path.join(folder, file), "rb") as f:
                    text = decode(f.read()) or ""
                for part in re.findall(r"[^\"'`<>{}$\n]+", text):
                    if len(squeeze(part)) >= PROTOTYPE_SENTENCE and len(re.findall("[가-힣]", part)) >= PROTOTYPE_SENTENCE // 2:
                        lines.add(part.strip())
    return lines


def without_interface_text(name, text):
    """Drops the exact declaration of each listed constant from its own file. A second copy there still counts."""
    for (path, constant), digest in INTERFACE_TEXT.items():
        if name == path:
            for line in re.finditer(r'^[ \t]*public const string ' + constant + r' = "([^"\\\n]*)";[ \t]*\r?$', text, re.M):
                if hashlib.sha256(line[1].encode()).hexdigest() == digest:
                    text = text[:line.start()] + text[line.end():]
                    break
    return text


def secret_pairs(chapters):
    """
    (answers, roads, unlocks, reactions): sets of ID pairs that give away a solution, the map, how something is
    unlocked, or where and with which other claim a solved claim is answered, when they appear together.
    A spot is written place_number.
    """
    answers, roads, unlocks, reactions = set(), set(), set(), set()
    ids = lambda cell: re.findall(r"[A-Za-z]+\d+|[a-z]{3,}", cell or "")
    for tables in chapters.values():
        for row in tables["모순"]:
            answers.add(frozenset((row["주장"], row["반증"])))
            reactions |= {frozenset((row["주장"], place)) for place in ids(row["장면 장소"])}
        # Claims that mention the same scene, in either table and even inside a condition only.
        claims = {}
        for claim, cell in ([(row["주장"], row["반박 후 장면"]) for row in tables["모순"]]
                            + [(row["키"], row["장면 순서 및 조건식"]) for row in tables["호출표"] if row["행동"] == "모순"]):
            for scene in re.findall(r"[A-Za-z0-9]+_\w+", cell or "", re.A):
                claims.setdefault(scene, set()).add(claim)
        reactions |= {frozenset((a, b)) for together in claims.values() for a in together for b in together}
        for row in tables["반론"]:
            memos = ids(row["제출 메모"]) + ids(row["지원"])
            answers |= {frozenset((key, m)) for m in memos for key in [row["반론 ID"], *ids(row["대상"]), *memos]}
        # The motive and the places of the case, whichever rebuttal asks for them.
        solved = {stage: {row["대상"] for row in tables["반론"] if row["단계"] == stage and row["대상"] != "*"} for stage in ("why", "where")}
        answers |= {frozenset((motive, place)) for motive in solved["why"] for place in solved["where"]}
        for row in tables["장소"]:
            roads |= {frozenset((row["장소 ID"], other)) for other in ids(row["인접 칸"])}
        for row in tables["메모"]:
            unlocks |= {frozenset((row["ID"], other)) for other in ids(row["필요 메모"]) + ids(row["선행 모순"])}
        for row in tables["조사점"]:
            unlocks |= {frozenset((row["장소"] + "_" + row["번호"], memo)) for memo in ids(row["메모"])}
    return tuple({p for p in pairs if len(p) == 2} for pairs in (answers, roads, unlocks, reactions))


def solutions(chapters):
    """
    ([(all place IDs, places of the solution)], [rebuttal IDs in the order they are asked]) of every chapter.
    Neither shows in pairs: two of the places are an ordinary road, and two rebuttals say nothing yet.
    """
    places, orders = [], []
    for tables in chapters.values():
        asked = [row for row in tables["반론"] if (row["제출 메모"] or "").strip()]
        answer = {row["대상"] for row in asked if row["단계"] == "where"}
        if len(answer) >= 2:
            places.append(({row["장소 ID"] for row in tables["장소"]}, answer))
        orders.append([row["반론 ID"] for stage in ("who", "why", "where") for row in asked if row["단계"] == stage])
    return places, orders


class PrivateFiles:
    """Finds exact copies of local-only files. Sizes are compared first, so large archives are rarely read."""
    TEXT = (".txt", ".md", ".html", ".htm", ".csv", ".json", ".xml")

    def __init__(self, root):
        self.sizes = {}
        for top in ("_private", os.path.join("Assets", "_LocalOnly")):
            for folder, _, files in os.walk(os.path.join(root, top)):
                for file in files:
                    path = os.path.join(folder, file)
                    size = os.path.getsize(path)
                    # Git may have stored text with other line ends.
                    text = file.lower().endswith(self.TEXT)
                    if size >= 64 and not file.endswith(".meta"):
                        self.sizes.setdefault(self.read(path, True)[0] if text else size, []).append((path, text))
        self.hashes = {}

    @staticmethod
    def read(path, text):
        with open(path, "rb") as f:
            data = f.read()
        if text:
            data = data.replace(b"\r\n", b"\n")
        return len(data), hashlib.sha256(data).hexdigest()

    def has(self, size, digest, text):
        for path, is_text in self.sizes.get(size, ()):
            if is_text == text:
                if path not in self.hashes:
                    self.hashes[path] = self.read(path, text)[1]
                if self.hashes[path] == digest:
                    return True
        return False

    def contains(self, data):
        pointer = re.match(rb"version https://git-lfs\S*\noid sha256:([0-9a-f]{64})\nsize (\d+)", data)
        if pointer:
            return self.has(int(pointer[2]), pointer[1].decode(), False)
        plain = data.replace(b"\r\n", b"\n")
        return (self.has(len(data), hashlib.sha256(data).hexdigest(), False)
                or self.has(len(plain), hashlib.sha256(plain).hexdigest(), True))


def matcher(word):
    """Returns a function (text, squeezed text) -> bool."""
    short = squeeze(word)
    if len(short) >= 5 and (not word.isascii() or " " in word):
        return lambda text, squeezed: short in squeezed
    if word.isascii():
        # Korean particles may follow an ID directly.
        pattern = re.compile(r"(?<![A-Za-z0-9_])" + re.escape(word) + r"(?![A-Za-z0-9_])")
    else:
        pattern = re.compile(r"(?<!\w)" + re.escape(word))
    return lambda text, squeezed: pattern.search(text) is not None


class Checker:
    def __init__(self, root):
        self.root = root
        self.words = private_words(root)
        self.chapters = read_investigation(root)
        words = (self.words or set()) | investigation_words(self.chapters) | document_lines(root) | prototype_lines(root)
        # Plain IDs are looked up among the words of a file. Everything else is searched for.
        self.ids = {w for w in words if re.fullmatch(r"\w+", w, re.A)}
        self.matchers = [matcher(w) for w in words - self.ids]
        self.answers, self.roads, self.unlocks, self.reactions = secret_pairs(self.chapters)
        self.places, self.orders = solutions(self.chapters)
        self.files = PrivateFiles(root)
        self.guids = self.local_guids()
        self.personal = [os.path.abspath(root).replace("\\", "/").lower()]
        email = subprocess.run(["git", "config", "user.email"], cwd=root, capture_output=True).stdout.decode().strip()
        if email and not email.endswith("users.noreply.github.com"):
            self.personal.append(email.lower())
        self.problems = []

    def local_guids(self):
        guids = set()
        for folder, _, files in os.walk(os.path.join(self.root, "Assets", "_LocalOnly")):
            for file in files:
                if file.endswith(".meta"):
                    with open(os.path.join(folder, file), encoding="utf-8", errors="replace") as f:
                        found = re.search(r"guid: ([0-9a-f]{32})", f.read())
                    if found:
                        guids.add(found[1])
        return guids

    def add(self, name, problem):
        if (name, problem) not in self.problems:
            self.problems.append((name, problem))

    def count_private(self, text):
        squeezed = squeeze(text)
        found = self.ids.intersection(re.findall(r"\w+", text, re.A))
        return len(found) + sum(1 for match in self.matchers if match(text, squeezed))

    def count_pairs(self, text, pairs):
        places = {}
        wanted = set().union(*pairs) if pairs else ()
        for token in re.finditer(r"\w+", text, re.A):
            if token[0] in wanted:
                places.setdefault(token[0], []).append(token.start())
        # A table keeps the place and the number of a spot in two cells.
        for token in re.finditer(r"(?<!\w)([A-Za-z]+\d+)[\s\"'|,()\[\]:.-]+(\d+)(?!\w)", text, re.A):
            if f"{token[1]}_{token[2]}" in wanted:
                places.setdefault(f"{token[1]}_{token[2]}", []).append(token.start())
        return sum(any(abs(a - b) <= PAIR_DISTANCE for a in places.get(x, ()) for b in places.get(y, ()))
                   for x, y in map(tuple, pairs))

    @staticmethod
    def lists(text, wanted, distance):
        """The wanted IDs of a text in the order they stand, split where they are further apart than the distance."""
        found, last = [], None
        for token in re.finditer(r"\w+", text, re.A):
            if token[0] in wanted:
                if last is None or token.start() - last > distance:
                    found.append([])
                found[-1].append(token[0])
                last = token.end()
        return found

    def names_the_places(self, text):
        return any(set(found) == answer for every, answer in self.places for distance in LIST_DISTANCES
                   for found in self.lists(text, every, distance))

    def tells_the_order(self, text):
        for order in self.orders:
            for found in self.lists(text, set(order), PAIR_DISTANCE):
                # The same ID twice in a row is still one step.
                found = [f for i, f in enumerate(found) if i == 0 or f != found[i - 1]]
                for i in range(len(found) - REBUTTALS_IN_ORDER + 1):
                    for j in range(len(order) - REBUTTALS_IN_ORDER + 1):
                        if found[i:i + REBUTTALS_IN_ORDER] == order[j:j + REBUTTALS_IN_ORDER]:
                            return True
        return False

    def path(self, name):
        # Resource files are named after their ID.
        if self.count_private(name.replace("TODO_", "")):
            self.add(name, "파일 이름에 실제 시나리오의 ID")
        if ARCHIVE.search(name):
            self.add(name, "내용을 확인할 수 없는 압축 파일")
        if PRIVATE_PATH.search(name):
            self.add(name, "비공개 전용 경로")
        if DOCUMENT.search(name):
            self.add(name, "원본 문서 형식")
        if LFS_TYPE.search(name) and not name.startswith(PUBLIC_MEDIA):
            self.add(name, "공개 승인 목록 밖의 이미지·음원·영상")
        if TABLE.search(name) and not name.startswith(PUBLIC_CSV):
            self.add(name, "합성 데이터 폴더 밖의 표 파일")
        if SHIPPED_FOLDER.search(name) and SHIPPED_DATA.search(name) and not name.startswith(SHIPPED_ALLOWED):
            self.add(name, "빌드에 자동 포함되는 폴더의 데이터")

    def content(self, name, data):
        if self.files.contains(data):
            self.add(name, "비공개 폴더의 파일과 같은 내용")
        text = decode(data)
        if text is None:
            if not BINARY.search(name):
                self.add(name, "내용을 확인할 수 없는 형식")
            return
        # Unity and JSON write Korean as \uXXXX.
        text = re.sub(r"\\u([0-9A-Fa-f]{4})", lambda m: chr(int(m[1], 16)), text)
        hits = self.count_private(without_interface_text(name, text))
        if hits:
            self.add(name, f"실제 시나리오의 문장 또는 ID {hits}종")
        if self.count_pairs(text, self.answers):
            self.add(name, "실제 추리 정답 조합")
        if self.names_the_places(text):
            self.add(name, "실제 정답 장소의 나열")
        if self.tells_the_order(text):
            self.add(name, "실제 반론 순서")
        if self.count_pairs(text, self.unlocks):
            self.add(name, "실제 해금 조건 또는 메모 획득처")
        if self.count_pairs(text, self.reactions):
            self.add(name, "실제 모순의 반응 장소 또는 장면을 공유하는 주장")
        if self.count_pairs(text, self.roads) >= ROADS_IN_A_MAP:
            self.add(name, "실제 장소 연결 구조")
        if any(g in self.guids for g in re.findall(r"(?<![0-9a-f])[0-9a-f]{32}(?![0-9a-f])", text)):
            self.add(name, "로컬 전용 에셋 GUID 참조")
        if VALIDATOR_LOG.search(text):
            self.add(name, "검증 보고서 또는 로그 내용")
        if CREDENTIAL.search(text):
            self.add(name, "인증 정보 형식")
        plain = re.sub(r"[\\/]+", "/", text).lower()
        if PERSONAL_PATH.search(text) or any(p in plain for p in self.personal):
            self.add(name, "개인 경로 또는 이메일")

    def metas(self, changed, tracked):
        for name in changed:
            if not name.startswith("Assets/") or name.endswith(".gitkeep"):
                continue
            if name.endswith(".meta"):
                owner = name[:-5]
                if owner not in tracked and not any(t.startswith(owner + "/") for t in tracked):
                    self.add(name, "대상이 없는 .meta")
            elif name + ".meta" not in tracked:
                self.add(name, ".meta 누락")

    def blobs(self, items):
        """items: (name, blob id). Reads the exact bytes Git stores, not the working copy."""
        items = list(items)
        if not items:
            return
        out = git(self.root, "cat-file", "--batch", data="".join(b + "\n" for _, b in items).encode())
        at = 0
        for name, _ in items:
            end = out.index(b"\n", at)
            header = out[at:end].split()
            if len(header) != 3 or header[1] != b"blob":
                raise CheckError("blob을 읽을 수 없음: " + name)
            size = int(header[2])
            data = out[end + 1:end + 1 + size]
            at = end + 1 + size + 1
            self.path(name)
            self.content(name, data)
            if LFS_TYPE.search(name) and not data.startswith(b"version https://git-lfs"):
                self.add(name, "Git LFS로 저장되지 않음")


def raw_entries(raw):
    """(name, blob id) of added or changed files in `git diff --raw -z --no-renames`."""
    parts = raw.decode("utf-8", "replace").split("\0")
    entries = []
    for i, part in enumerate(parts):
        if part.lstrip("\n").startswith(":"):
            fields = part.lstrip("\n").split()
            if fields[1] != "160000" and fields[4][0] != "D":
                entries.append((parts[i + 1], fields[3]))
    return entries


HOOK = '#!/bin/sh\nexec python "$(git rev-parse --show-toplevel)/tools/check_public_safety.py"\n'
# Git LFS has a pre-push hook of its own. It is kept, and gets the same list of refs afterwards.
PUSH_HOOK = """#!/bin/sh
refs=$(cat)
[ -n "$refs" ] || exit 0
printf '%s\\n' "$refs" | python "$(git rev-parse --show-toplevel)/tools/check_public_safety.py" --push || exit 1
next="$(dirname "$0")/pre-push.next"
[ -f "$next" ] || exit 0
printf '%s\\n' "$refs" | "$next" "$@"
"""


def install_hook(root):
    commit, push, after = (os.path.join(root, git(root, "rev-parse", "--git-path", "hooks/" + name).decode().strip())
                           for name in ("pre-commit", "pre-push", "pre-push.next"))
    if os.path.exists(commit) or os.path.exists(after):
        raise CheckError("이미 hook이 있어 바꾸지 않았습니다.")
    if os.path.exists(push):
        os.rename(push, after)
    for hook, text in ((commit, HOOK), (push, PUSH_HOOK)):
        os.makedirs(os.path.dirname(hook), exist_ok=True)
        with open(hook, "w", encoding="utf-8", newline="\n") as f:
            f.write(text)
        os.chmod(hook, 0o755)
    print("pre-commit과 pre-push hook을 설치했습니다.")


def pushed(lines):
    """The commits of a push that no remote has yet, one list of revisions for each ref. Deleted refs add nothing."""
    refs = [line.split() for line in lines if line.strip()]
    if any(len(ref) != 4 for ref in refs):
        raise CheckError("Push할 내용을 읽을 수 없습니다.")
    return [(ref[1], [ref[1], "--not", "--remotes"]) for ref in refs if ref[1].strip("0")]


def main(argv=None):
    parser = argparse.ArgumentParser(description="공개 저장소 유출 검사")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--since", metavar="BASE", help="BASE 이후 브랜치의 모든 커밋")
    mode.add_argument("--all", action="store_true", help="작업 폴더의 추적 파일과 추적 후보")
    mode.add_argument("--text", metavar="FILE", help="공개할 글 하나")
    mode.add_argument("--install-hook", action="store_true", help="커밋과 Push를 자동 검사")
    mode.add_argument("--push", action="store_true", help="Push할 새 커밋. pre-push hook이 사용")
    args = parser.parse_args(argv)
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
    try:
        root = git(None, "rev-parse", "--show-toplevel").decode("utf-8").strip()
        if args.install_hook:
            install_hook(root)
            return 0
        checker = Checker(root)
        if args.text:
            with open(args.text, "rb") as f:
                data = f.read()
            if decode(data) is None:
                raise CheckError("글을 읽을 수 없습니다. UTF-8로 저장해 주세요.")
            checker.content(args.text, data)
            count = 1
        elif args.all:
            files = names(git(root, "ls-files", "-co", "--exclude-standard", "-z"))
            files = sorted({f for f in files if os.path.isfile(os.path.join(root, f))})
            for name in files:
                checker.path(name)
                with open(os.path.join(root, name), "rb") as f:
                    checker.content(name, f.read())
            checker.metas(files, set(files))
            count = len(files)
        else:
            if args.since or args.push:
                ranges = pushed(sys.stdin) if args.push else [("HEAD", [args.since + "..HEAD"])]
            else:
                ranges = [(None, None)]
            count = 0
            for tip, revisions in ranges:
                if tip:
                    raw = git(root, "log", "--raw", "-z", "--no-renames", "--no-abbrev", "-m", "--format=", *revisions)
                    tracked = set(names(git(root, "ls-tree", "-r", "-z", "--name-only", tip)))
                    for message in git(root, "log", "--format=%B", *revisions).splitlines():
                        checker.content("커밋 메시지", message)
                else:
                    raw = git(root, "diff", "--cached", "--raw", "-z", "--no-renames", "--no-abbrev")
                    tracked = set(names(git(root, "ls-files", "-z")))
                entries = sorted(set(raw_entries(raw)))
                checker.blobs(entries)
                checker.metas([n for n, _ in entries if n in tracked], tracked)
                count += len(entries)
    except (CheckError, OSError) as error:
        print("검사 실패:", error)
        return 2

    if checker.words is None:
        print("주의: 이 PC에 비공개 원본이 없어 실제 문장과 ID는 대조하지 못했습니다.")
    if not checker.chapters:
        print("주의: 이 PC에 비공개 수사 원본이 없어 수사 데이터는 대조하지 못했습니다.")
    for name, problem in checker.problems:
        print(f"문제: {name}: {problem}")
    print(f"검사 {count}개, 문제 {len(checker.problems)}건: {'실패' if checker.problems else '통과'}")
    return 1 if checker.problems else 0


if __name__ == "__main__":
    sys.exit(main())
