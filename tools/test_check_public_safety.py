"""python -m unittest discover -s tools"""
import contextlib
import io
import os
import shutil
import subprocess
import tempfile
import unittest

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


if __name__ == "__main__":
    unittest.main()
