"""python -m unittest discover -s tools"""
import contextlib
import hashlib
import io
import os
import shutil
import subprocess
import tempfile
import unittest
from unittest import mock

import check_public_safety as check

GUID = "0123456789abcdef0123456789abcdef"


class PublicSafetyTest(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(ignore_cleanup_errors=True)
        self.addCleanup(self.temp.cleanup)
        self.addCleanup(os.chdir, os.getcwd())
        os.chdir(self.temp.name)
        self.git("init", "-q", "-b", "main")
        self.git("config", "user.email", "someone@example.com")
        self.git("config", "user.name", "someone")
        self.git("config", "core.autocrlf", "false")
        # Invented stand-ins for the private tables.
        self.write("_private/scenario/x - String.csv", "id,ko\nq_01,\"비밀 문장입니다\n둘째 줄도 비밀\"\nname_z,몽룡\n")
        self.write("_private/scenario/x - Scenario.csv", "scene,step,cmd,target,text,memo\n9_01,1,bg,bg_secret,,비밀 메모 내용\n9_01,2,say,,q_01,독백\n")
        self.write("_private/scenario/x - Character.csv", "id,name_string_id\nsecretive,name_z\n")
        self.write("Assets/_LocalOnly/a.asset.meta", f"guid: {GUID}\n")
        self.write(".gitignore", "/_private/\n/Assets/_LocalOnly/\n")
        self.git("add", ".gitignore")
        self.git("commit", "-q", "-m", "base")

    def git(self, *args):
        subprocess.run(["git", *args], check=True, capture_output=True)

    def write(self, name, text, encoding="utf-8"):
        os.makedirs(os.path.dirname(name) or ".", exist_ok=True)
        with open(name, "wb") as f:
            f.write(text if isinstance(text, bytes) else text.encode(encoding))

    def run_check(self, *args):
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            code = check.main(list(args))
        self.assertNotIn("비밀 문장입니다", out.getvalue())
        return code, out.getvalue()

    def assert_found(self, name, text, problem, encoding="utf-8"):
        self.write(name, text, encoding)
        self.git("add", "-f", name)
        code, out = self.run_check()
        self.assertEqual(1, code, out)
        self.assertIn(problem, out)
        self.git("rm", "-q", "--cached", "-f", name)

    def test_ordinary_files_pass(self):
        self.write("Assets/_Soulstake/Data/VisualNovel/Sample/Tables/String.csv", "id,ko\nt1,공개 문장\n")
        self.write("Assets/_Soulstake/Data/VisualNovel/Sample/Tables/String.csv.meta", "guid: ffffffffffffffffffffffffffffffff\n")
        self.write("docs/a.md", "bg, news, `Assets/_LocalOnly/` 설명, 독백 표현과 https://github.com/x/y\n")
        self.git("add", "Assets/_Soulstake", "docs")
        code, out = self.run_check()
        self.assertEqual(0, code, out)

    def test_private_text_in_any_form(self):
        self.assert_found("a.cs", 'var s = "비밀 문장입니다";', "실제 시나리오")
        self.assert_found("a.md", "둘째 줄도 비밀", "실제 시나리오")
        self.assert_found("a.md", "비밀 메모 내용", "실제 시나리오")
        self.assert_found("a.md", "bg_secret", "실제 시나리오")
        self.assert_found("a.md", "9_01", "실제 시나리오")
        self.assert_found("a.md", "인물 몽룡 등장", "실제 시나리오")
        self.assert_found("a.md", "몽룡은 갔다", "실제 시나리오")
        self.assert_found("a.md", "bg_secret을 쓴다", "실제 시나리오")
        self.assert_found("a.asset", 'm_text: "비밀\n    문장입니다"', "실제 시나리오")
        self.assert_found("a.cs", 'var s = "비밀 \\"문장\\"입니다";', "실제 시나리오")
        self.assert_found("a.asset", 'text: "\\uBABD\\uB8E1"', "실제 시나리오")
        self.assert_found("a.txt", "비밀 문장입니다", "실제 시나리오", "utf-16")
        self.assert_found("a.txt", "비밀 문장입니다", "실제 시나리오", "cp949")

    def add_chapter(self):
        """An invented chapter. Names, map and answers have nothing in common with the game."""
        folder = "_private/investigation/x/CSV/"
        tables = {
            "Scenario": "scene,step,cmd,text,memo\nz_hall,1,say,z_hall_001,표정 몹시 놀란 얼굴\n",
            "String": "id,ko\nz_hall_001,등대에는 아무도 없었어요. 문은 열려 있었고요.\nname_kim,달래\nz_hall_002,네.\n",
            "Character": "id,name_string_id\ndallae,name_kim\n",
            "장면표": "scene,순번 수\nz_hall,1\n",
            "호출표": "행동,키,장면 순서 및 조건식\n첫방문,Q1,z_hall\n모순,N11,\"() => [has('N1') && 'z_quay', 'z_rope']\"\n"
                      "대화,N15,z_quay\n",
            "연출표": "scene,다음 순번,종류,연출 지시\nz_hall,1,stage,[효과음: 파도가 세게 친다]\n",
            "장소": "장소 ID,장소,인접 칸\nQ1,붉은 등대,\"Q2, Q3\"\nQ2,배 창고,\"Q1, Q3\"\nQ3,시장,\"Q1, Q2\"\n",
            "인물": "인물 키,표시 이름,성격\ndallae,달래,거짓말을 하면 귀가 빨개진다\n",
            "조사점": "장소,번호,대상,메모\nQ1,0,부서진 유리 등롱,N7\nQ1,4,마른 그물,\n",
            "메모": "ID,내용,필요 메모,선행 모순\nN1,그날 밤 등대에 불이 꺼져 있었다.,,\nN2,등대지기의 장갑,,\n"
                    "N5,젖은 밧줄 한 묶음,\"N8, N9\",\nN6,부두에서 들은 고함,,N1\n",
            "모순": "주장,반증,장면 장소,반박 후 장면\nN1,N2,즉시,z_hall\nN11,N12,Q3,z_quay\n"
                    "N13,N14,Q2,\"() => ['z_boat', !told('z_rope') && 'z_net']\"\n",
            "반론": "반론 ID,단계,대상,발언,제출 메모,지원\nT1,who,dallae,증거가 있다면 보여 주시죠.,N3 / N4,\n"
                    "T7,where,Q1,거기까지 어떻게 갔지요?,N16,\nT4,why,N17,왜 그랬다는 말씀인지요?,N18,N18\n"
                    "T9,why,*,그런 이유는 아닙니다만.,,\nT2,where,Q3,거긴 가 본 적도 없습니다.,N19,\n",
            "악령 대사": "발생 키,이름 공개 전,이름 공개 후\nany,서두를 것 없다.,서두르실 것 없습니다.\n",
            "규칙": "키,값\nsegments,5\n",
        }
        for table, text in tables.items():
            self.write(folder + table + ".csv", text)
        return folder

    def test_investigation_text(self):
        self.add_chapter()
        for text in ("문은 열려 있었고요.", "그날 밤 등대에 불이 꺼져 있었다", "거짓말을 하면 귀가 빨개진다", "증거가 있다면 보여 주시죠.",
                     "서두르실 것 없습니다.", "[효과음: 파도가 세게 친다]", "부서진 유리 등롱", "표정 몹시 놀란 얼굴",
                     "z_hall_001", "z_hall을 재생", "dallae", "달래가 왔다", "붉은 등대"):
            self.assert_found("a.md", text, "실제 시나리오")
        self.assert_found("Assets/z_hall.txt", "x", "파일 이름")

    def test_investigation_answers_and_map(self):
        self.add_chapter()
        self.assert_found("a.cs", 'Pair("N1", "N2")', "정답 조합")
        self.assert_found("a.md", "| N2 |\n| N1 |", "정답 조합")
        self.assert_found("a.md", "T1: N4", "정답 조합")
        self.assert_found("a.md", "N3과 N4를 함께 낸다", "정답 조합")
        self.assert_found("a.md", "Q1-Q2, Q2-Q3, Q3-Q1", "장소 연결")

    def test_motive_and_places_of_the_solution(self):
        self.add_chapter()
        self.assert_found("a.cs", 'Choose("N17", "Q3")', "정답 조합")
        self.assert_found("a.md", "T4: N18", "정답 조합")
        places = "정답 장소의 나열"
        for text in ("Q1과 Q3", "| Q3 | 가나다 | Q1 |", 'new[] { "Q3", "Q1", "Q3" }', "Q1, Q3" + "가" * 60 + "Q2"):
            self.assert_found("a.md", text, places)
        order = "실제 반론 순서"
        for text in ("T1 → T4 → T7", "T4, T7, T2", "| T1 |\n| T4 |\n| T4 |\n| T7 |", "T2 T1 T4 T7"):
            self.assert_found("a.md", text, order)
        # Every place is the map and not the solution.
        self.write("a.md", "Q1, Q2, Q3")
        self.git("add", "a.md")
        self.assertNotIn(places, self.run_check()[1])
        # One place, another road, other orders and too few of them.
        self.write("a.md", ("\n" + "가" * 200 + "\n").join(("Q3", "Q1, Q2", "T1, T2, T4, T7, T9", "T1, T4", "N17, Q2")))
        self.git("add", "a.md")
        code, out = self.run_check()
        self.assertEqual(0, code, out)

    def test_rebuttal_table_without_its_columns_is_never_a_pass(self):
        folder = self.add_chapter()
        self.write(folder + "반론.csv", "반론 ID,대상,발언,제출 메모\nT1,dallae,증거가 있다면 보여 주시죠.,N3\n")
        self.assertEqual(2, self.run_check()[0])

    def test_sentences_of_the_web_prototype(self):
        self.add_chapter()
        self.write("_private/investigation/x/web.html", "<p>등대로 가는 길을 먼저 살펴봐야 합니다</p><script>say('파도가 잦아들면 배를 띄울 수 있어요');b='확인'</script>")
        self.assert_found("a.cs", '"등대로 가는 길을 먼저 살펴봐야 합니다."', "실제 시나리오")
        self.assert_found("a.cs", '"파도가 잦아들면 배를 띄울 수 있어요"', "실제 시나리오")
        self.write("a.md", "확인")
        self.git("add", "a.md")
        self.assertEqual(0, self.run_check()[0])

    def test_unlock_conditions_and_sources(self):
        self.add_chapter()
        found = "실제 해금 조건"
        for text in ('Needs("N5", "N8")', "N9가 있으면 N5를 얻는다", "| N6 |\n| N1 |", "Q1_0: N7", "Q1,0,무언가,N7", "| Q1 | 0 | N7 |", "N7은 Q1의 0번이 아니라 Q1 0"):
            self.assert_found("a.md", text, found)
        self.write("a.md", "N5와 N1, Q1_4와 N7, Q1,10,N7, Q10,0,N7\n" + "가" * 200 + "\nN8과 N9, N6\n")
        self.git("add", "a.md")
        code, out = self.run_check()
        self.assertEqual(0, code, out)

    def test_contradiction_reactions(self):
        self.add_chapter()
        found = "반응 장소 또는 장면을 공유하는 주장"
        for text in ("모순,N11,1,s_new,,\n장소 Q3", "N11의 반응은 Q3에서", "| Q2 | N13 |", 'React("N13", "Q2")',
                     "N11과 N13은 순서에 따라 장면이 달라진다", "{ claim: N13 }, { claim: N11 }"):
            self.assert_found("a.md", text, found)
        self.assert_found("a.cs", 'new[] { "N12", "N11" }', "정답 조합")
        self.assert_found("a.cs", 'new[] { "N13", "N14" }', "정답 조합")
        # Another place, a claim without a place, a claim of its own, and a call of another action.
        self.write("a.md", ("\n" + "가" * 200 + "\n").join(("N11 Q1, N1, N15", "N13 Q3, N1, N15", "N1 Q3")))
        self.git("add", "a.md")
        code, out = self.run_check()
        self.assertEqual(0, code, out)

    def test_contradiction_table_without_its_columns_is_never_a_pass(self):
        folder = self.add_chapter()
        self.write(folder + "모순.csv", "주장,반증\nN1,N2\n")
        self.assertEqual(2, self.run_check()[0])

    def test_interface_text_is_allowed_in_one_constant_only(self):
        self.add_chapter()
        phrase = "아무도 없었어요"  # Part of nothing public: the invented chapter has it inside a line.
        self.write("_private/investigation/x/CSV/악령 대사.csv", f"발생 키,이름 공개 전,이름 공개 후\nany,{phrase},{phrase}\n")
        path, line = "Texts.cs", f'    public const string Nothing = "{phrase}";\n'
        rule = {(path, "Nothing"): hashlib.sha256(phrase.encode()).hexdigest()}
        with mock.patch.object(check, "INTERFACE_TEXT", rule):
            for end in ("\n", "\r\n"):
                self.write(path, ("class Texts\n{\n" + line + "}\n").replace("\n", end))
                self.git("add", path)
                code, out = self.run_check()
                self.assertEqual(0, code, out)
            self.git("rm", "-q", "--cached", "-f", path)
            same = "실제 시나리오"
            self.assert_found("Other.cs", line, same)
            self.assert_found("docs/Texts.cs", line, same)
            self.assert_found(path, line + f"// {phrase}\n", same)
            self.assert_found(path, line + line, same)
            self.assert_found(path, line.replace("Nothing", "Other"), same)
            self.assert_found(path, line.replace(phrase, phrase + " 정말"), same)
            self.assert_found(path, line.rstrip() + " // x\n", same)
            self.assert_found(path, line + "z_hall_001\n", same)
            self.assert_found(path, line + "문은 열려 있었고요.\n", same)
            self.assert_found(path, line + "N1 N2\n", "정답 조합")
            self.assert_found(path, line + "N5 N8\n", "해금 조건")
        self.assert_found(path, line, "실제 시나리오")

    def test_interface_text_names_a_file_without_the_phrase(self):
        for (path, constant), digest in check.INTERFACE_TEXT.items():
            self.assertTrue(path.endswith(".cs"))
            self.assertRegex(constant, r"^\w+$")
            self.assertRegex(digest, r"^[0-9a-f]{64}$")

    def test_short_ids_and_ordinary_words_pass(self):
        self.add_chapter()
        self.write("a.md", "N1 하나, Q1 하나, any, segments, 네. 표정, 시작, 수첩\n" + "가" * 200 + "\nN2\n")
        self.write("Assets/_Soulstake/Data/Investigation/Sample/Tables/장소.csv", "장소 ID,장소\nA,광장\n")
        self.write("Assets/_Soulstake/Data/Investigation/Sample/Tables/장소.csv.meta", "guid: " + "e" * 32 + "\n")
        self.git("add", "a.md", "Assets/_Soulstake")
        code, out = self.run_check()
        self.assertEqual(0, code, out)

    def test_copies_of_private_files(self):
        picture = b"\x89PNG\0" + bytes(range(256))
        self.write("_private/ref/board.png", picture)
        self.write("_private/ref/read me.txt", "처음 읽는 안내문입니다.\r\n" * 8)
        self.write("Assets/_LocalOnly/art.png", picture + b"2")
        same = "비공개 폴더의 파일과 같은 내용"
        self.assert_found("docs/other.txt", "처음 읽는 안내문입니다.\n" * 8, same)
        self.assert_found("Assets/_Soulstake/Data/VisualNovel/Sample/a.png", picture, same)
        self.assert_found("Assets/_Soulstake/Data/VisualNovel/Sample/b.png", picture + b"2", same)
        pointer = f"version https://git-lfs.github.com/spec/v1\noid sha256:{hashlib.sha256(picture).hexdigest()}\nsize {len(picture)}\n"
        self.assert_found("Assets/_Soulstake/Data/VisualNovel/Sample/c.png", pointer, same)
        self.assert_found("Assets/_Soulstake/Art/new.png", "version https://git-lfs.github.com/spec/v1\n", "승인 목록 밖")
        self.assert_found("docs/prototype.html", "<p>x</p>", "원본 문서")

    def test_planning_document_lines(self):
        self.add_chapter()
        line = "두 말이 겹치면 등대 앞에서 나란히 보여 주고 이동은 평소와 같은 조건으로 진행합니다."
        self.write("_private/investigation/x/spec.md", "# 명세\n\n" + line + "\n")
        self.assert_found("docs/a.md", "- " + line, "실제 시나리오")

    def test_incomplete_investigation_is_never_a_pass(self):
        folder = self.add_chapter()
        self.assertEqual(0, self.run_check()[0])
        os.rename(folder + "메모.csv", folder + "메모 (1).csv")
        self.assert_found("a.md", "그날 밤 등대에 불이 꺼져 있었다", "실제 시나리오")
        os.remove(folder + "메모 (1).csv")
        self.assertEqual(2, self.run_check()[0])
        self.write(folder + "메모.csv", "wrong,header\n1,2\n")
        self.assertEqual(2, self.run_check()[0])
        shutil.rmtree(folder)
        self.assertEqual(2, self.run_check()[0])

    def test_misplaced_files(self):
        self.assert_found("_private/note.md", "x", "비공개 전용 경로")
        self.assert_found("Assets/_LocalOnly/b.txt", "x", "비공개 전용 경로")
        self.assert_found("Assets/TODO_bg_secret.txt", "x", "파일 이름")
        self.assert_found(".env.local", "x", "비공개 전용 경로")
        self.assert_found("docs/a.zip", "x", "압축 파일")
        self.assert_found("docs/a.md", "비밀 문장".encode("utf-16-le"), "확인할 수 없는 형식")
        self.assert_found("docs/plan.pdf", "x", "원본 문서")
        self.assert_found("Assets/_Soulstake/Data/Scenario.csv", "a,b\n", "합성 데이터 폴더 밖")
        self.assert_found("Assets/StreamingAssets/story.json", "{}", "빌드에 자동 포함")
        self.assert_found("Assets/_Soulstake/Resources/Story.asset", "x", "빌드에 자동 포함")

    def test_references_logs_and_credentials(self):
        self.assert_found("Assets/a.prefab", f"m: {{fileID: 1, guid: {GUID}, type: 2}}", "GUID")
        self.assert_found("Assets/a.shadergraph", f'{{"m_GUID": "{GUID}"}}', "GUID")
        self.assert_found("a.md", "/c/Us" + "ers/someone/x", "개인 경로")
        self.assert_found("docs/r.md", "[Warning] " + "resource.missing | Scenario 행 5 | scene x", "검증 보고서")
        self.assert_found("docs/r.md", "[Error] " + "invest.reference | 악령 대사 행 3 | 값", "검증 보고서")
        self.assert_found("docs/r.md", "[Info] " + "invest.cues | 연출표 | 미적용", "검증 보고서")
        self.assert_found("a.md", "ghp_" + "a" * 36, "인증 정보")
        self.assert_found("a.md", "C:" + "\\Users\\someone\\x", "개인 경로")
        self.assert_found("a.md", "someone@example.com", "개인 경로")
        self.assert_found("Assets/a.png", b"\x89PNG\0", "LFS")
        self.assert_found("Assets/a.cs", "x", ".meta 누락")

    def test_reads_the_staged_version(self):
        self.write("a.md", "비밀 문장입니다")
        self.git("add", "a.md")
        self.write("a.md", "고친 문장")
        self.assertEqual(1, self.run_check()[0])

    def test_since_finds_text_removed_by_a_later_commit(self):
        self.write("a.md", "비밀 문장입니다")
        self.git("add", "a.md")
        self.git("commit", "-q", "-m", "one")
        self.write("a.md", "고친 문장")
        self.git("commit", "-q", "-am", "two")
        self.assertEqual(0, self.run_check()[0])
        self.assertEqual(1, self.run_check("--since", "HEAD~2")[0])

    def test_all_text_and_missing_sources(self):
        self.write("new.md", "비밀 문장입니다")
        self.assertEqual(1, self.run_check("--all")[0])
        self.assertEqual(1, self.run_check("--text", "new.md")[0])
        self.write("wide.md", "문장 하나".encode("utf-16-le"))
        self.assertEqual(2, self.run_check("--text", "wide.md")[0])
        shutil.rmtree("_private")
        code, out = self.run_check()
        self.assertEqual(0, code)
        self.assertIn("대조하지 못했습니다", out)

    def test_incomplete_sources_are_never_a_pass(self):
        name = "_private/scenario/x - String"
        os.rename(name + ".csv", name + " (1).csv")
        self.assert_found("a.md", "비밀 문장입니다", "실제 시나리오")
        os.remove(name + " (1).csv")
        self.assertEqual(2, self.run_check()[0])
        self.write(name + ".csv", "wrong,header\n1,2\n")
        self.assertEqual(2, self.run_check()[0])

    def test_hook_blocks_a_commit(self):
        self.assertEqual(2, self.run_check("--since", "no-such-ref")[0])
        self.assertEqual(0, self.run_check("--install-hook")[0])
        self.assertEqual(2, self.run_check("--install-hook")[0], "기존 hook은 바꾸지 않는다.")
        with open(check.__file__, "rb") as f:
            self.write("tools/check_public_safety.py", f.read())
        self.write("a.md", "비밀 문장입니다")
        self.git("add", "a.md")
        with self.assertRaises(subprocess.CalledProcessError):
            self.git("commit", "-q", "-m", "leak")
        self.write("a.md", "고친 문장")
        self.git("add", "a.md")
        self.git("commit", "-q", "-m", "clean")

    def test_hook_blocks_a_push_of_new_commits_only(self):
        self.git("init", "-q", "--bare", "remote.git")
        self.git("remote", "add", "origin", "remote.git")
        with open(check.__file__, "rb") as f:
            self.write("tools/check_public_safety.py", f.read())
        self.write("a.md", "비밀 문장입니다")
        self.git("add", "a.md")
        self.git("commit", "-q", "-m", "leak")
        # A hook that was there before still runs, and gets the refs.
        self.write(".git/hooks/pre-push", "#!/bin/sh\ncat > before.txt\n")
        os.chmod(".git/hooks/pre-push", 0o755)
        self.assertEqual(0, self.run_check("--install-hook")[0])
        with self.assertRaises(subprocess.CalledProcessError):
            self.git("push", "-q", "origin", "main")
        self.assertFalse(os.path.exists("before.txt"))
        # Mended files do not mend the history that goes along with them.
        self.write("a.md", "고친 문장")
        self.git("commit", "-qam", "clean")
        with self.assertRaises(subprocess.CalledProcessError):
            self.git("push", "-q", "origin", "main")
        # What is public already cannot be stopped any more, so it does not stop the next push either.
        self.git("push", "-q", "--no-verify", "origin", "main")
        self.write("b.md", "새 문장")
        self.git("add", "b.md")
        self.git("commit", "-q", "-m", "more")
        self.git("push", "-q", "origin", "main")
        with open("before.txt", encoding="utf-8") as f:
            self.assertIn("refs/heads/main", f.read())
        self.git("commit", "-q", "--allow-empty", "-m", "비밀 문장입니다")
        with self.assertRaises(subprocess.CalledProcessError):
            self.git("push", "-q", "origin", "HEAD:refs/heads/other")
        self.git("push", "-q", "origin", "--delete", "main")


if __name__ == "__main__":
    unittest.main()
