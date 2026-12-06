#!/usr/bin/env python3
"""
EN: Repository consistency checks (run locally and in CI):
      1. Resources/Lang/*.json have the same keys and the same {n} placeholders.
      2. Every Loc.T("key") used in the C# code exists in the translations (and sound.<id> exist for every bundled sound).
      3. Comments follow the bilingual standard: a comment block with "EN:" must also have "ES:" (and vice versa),
         and every XML doc block (///) must have both.
      4. No Spanish text is hard-coded in C# strings (user-visible text belongs in Resources/Lang).
    Usage:  python .github/scripts/check_i18n.py            (from the repository root)
ES: Comprobaciones de coherencia del repositorio (se ejecutan en local y en CI):
      1. Resources/Lang/*.json tienen las mismas claves y los mismos marcadores {n}.
      2. Cada Loc.T("clave") usada en el código C# existe en las traducciones (y existe sound.<id> por cada sonido incluido).
      3. Los comentarios siguen el estándar bilingüe: un bloque con "EN:" debe tener también "ES:" (y al revés),
         y todo bloque de documentación XML (///) debe tener ambos.
      4. No hay texto en español escrito a mano en cadenas de C# (el texto visible va en Resources/Lang).
    Uso:  python .github/scripts/check_i18n.py            (desde la raíz del repositorio)
"""
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
LANG_DIR = ROOT / "Resources" / "Lang"
SKIP_DIRS = {"bin", "obj", ".git", ".vs", "publish", "node_modules"}

SPANISH_CHARS = set("áéíóúñÁÉÍÓÚÑ¿¡üÜ")
ALLOWED_SPANISH_STRINGS = {"Español"}          # EN: native language name / ES: nombre nativo del idioma

errors, warnings = [], []


def cs_files():
    for path in sorted(ROOT.rglob("*.cs")):
        if not SKIP_DIRS.intersection(path.relative_to(ROOT).parts):
            yield path


def rel(path):
    return path.relative_to(ROOT).as_posix()


# ---------------------------------------------------------------- 1. translation files
def load_languages():
    langs = {}
    for path in sorted(LANG_DIR.glob("*.json")):
        try:
            langs[path.stem] = json.loads(path.read_text(encoding="utf-8"))
        except json.JSONDecodeError as ex:
            errors.append(f"{rel(path)}: invalid JSON ({ex})")
    return langs


def placeholders(text):
    return sorted(set(re.findall(r"\{(\d+)", text)))


def check_language_files(langs):
    if "en" not in langs:
        errors.append("Resources/Lang/en.json is missing (English is the fallback language)")
        return
    base = langs["en"]
    for code, data in langs.items():
        for key, value in data.items():
            if not isinstance(value, str) or not value.strip():
                errors.append(f"{code}.json: empty or non-text value for '{key}'")
        if code == "en":
            continue
        for key in sorted(set(base) - set(data)):
            errors.append(f"{code}.json: missing key '{key}'")
        for key in sorted(set(data) - set(base)):
            errors.append(f"{code}.json: extra key '{key}' (not in en.json)")
        for key in sorted(set(base) & set(data)):
            if placeholders(base[key]) != placeholders(data[key]):
                errors.append(f"{code}.json: placeholders of '{key}' differ from en.json "
                              f"({placeholders(data[key])} vs {placeholders(base[key])})")


# ---------------------------------------------------------------- 2. keys used in code
def check_keys_used(langs):
    base = set(langs.get("en", {}))
    used, prefixes = {}, set()
    for path in cs_files():
        text = path.read_text(encoding="utf-8")
        for match in re.finditer(r'Loc\.T\(\s*"([^"]+)"', text):
            used.setdefault(match.group(1), rel(path))
        for match in re.finditer(r'Loc\.T\(\s*\$"([^"{]+)\{', text):
            prefixes.add(match.group(1))

    for key, where in sorted(used.items()):
        if key not in base:
            errors.append(f"{where}: Loc.T(\"{key}\") has no entry in en.json")

    # EN: sound.<id> for every candidate sound / ES: sound.<id> por cada sonido candidato
    catalog = ROOT / "Services" / "SoundCatalog.cs"
    if catalog.exists():
        text = catalog.read_text(encoding="utf-8")
        ids = re.findall(r'new\("([a-z0-9_]+)"\)', text) + ["windows", "custom"]
        for sound_id in ids:
            if f"sound.{sound_id}" not in base:
                errors.append(f"SoundCatalog.cs: translation 'sound.{sound_id}' is missing")
            used.setdefault(f"sound.{sound_id}", "SoundCatalog.cs")
        wav_dir = ROOT / "Resources" / "Sounds"
        for sound_id in ids[:-2]:
            if wav_dir.exists() and not (wav_dir / f"{sound_id}.wav").exists():
                warnings.append(f"Resources/Sounds/{sound_id}.wav not found (the sound will not be offered)")

    for key in sorted(base - set(used)):
        if not any(key.startswith(p) for p in prefixes):
            warnings.append(f"en.json: key '{key}' is not used by the code")


# ---------------------------------------------------------------- 3. bilingual comments
def check_comments():
    for path in cs_files():
        lines = path.read_text(encoding="utf-8").splitlines()
        i = 0
        while i < len(lines):
            stripped = lines[i].strip()
            if not stripped.startswith("//") and not re.search(r"\s//\s", lines[i]):
                i += 1
                continue
            # EN: collect a block of consecutive comment lines / ES: reúne un bloque de líneas de comentario seguidas
            start, block, is_doc = i, [], False
            while i < len(lines):
                s = lines[i].strip()
                trailing = re.search(r"\s//\s?(.*)$", lines[i])
                if s.startswith("//"):
                    block.append(s)
                    is_doc = is_doc or s.startswith("///")
                elif trailing and not s.startswith("//") and block == []:
                    block.append("// " + trailing.group(1))
                    i += 1
                    break
                else:
                    break
                i += 1
            joined = "\n".join(block)
            has_en = bool(re.search(r"\bEN:", joined))
            has_es = bool(re.search(r"\bES:", joined))
            where = f"{rel(path)}:{start + 1}"
            if has_en != has_es:
                errors.append(f"{where}: comment has {'EN' if has_en else 'ES'} but not "
                              f"{'ES' if has_en else 'EN'}")
            elif is_doc and not (has_en and has_es) and "<summary>" in joined:
                errors.append(f"{where}: XML doc <summary> must contain EN: and ES:")


# ---------------------------------------------------------------- 4. no hard-coded Spanish
def strip_comment(line):
    out, i, in_str, verbatim = [], 0, False, False
    while i < len(line):
        c = line[i]
        if in_str:
            out.append(c)
            if verbatim:
                if c == '"':
                    if i + 1 < len(line) and line[i + 1] == '"':
                        out.append('"'); i += 1
                    else:
                        in_str = False
            else:
                if c == "\\" and i + 1 < len(line):
                    out.append(line[i + 1]); i += 1
                elif c == '"':
                    in_str = False
            i += 1
            continue
        if c == "/" and i + 1 < len(line) and line[i + 1] == "/":
            break
        if c == '"':
            in_str = True
            verbatim = i > 0 and line[i - 1] == "@" or (i > 1 and line[i - 2:i] in ("$@", "@$"))
        out.append(c)
        i += 1
    return "".join(out)


def check_hardcoded_spanish():
    for path in cs_files():
        for number, line in enumerate(path.read_text(encoding="utf-8").splitlines(), 1):
            code = strip_comment(line)
            if not any(ch in SPANISH_CHARS for ch in code):
                continue
            literals = re.findall(r'"((?:[^"\\]|\\.)*)"', code)
            for literal in literals:
                if any(ch in SPANISH_CHARS for ch in literal) and literal not in ALLOWED_SPANISH_STRINGS:
                    errors.append(f"{rel(path)}:{number}: Spanish text in a C# string: \"{literal[:50]}\" "
                                  f"(move it to Resources/Lang)")


def main():
    langs = load_languages()
    check_language_files(langs)
    check_keys_used(langs)
    check_comments()
    check_hardcoded_spanish()

    for w in warnings:
        print(f"warning: {w}")
    for e in errors:
        print(f"ERROR:   {e}")
    en = len(langs.get("en", {}))
    print(f"\n{len(langs)} language(s), {en} keys, {len(errors)} error(s), {len(warnings)} warning(s)")
    return 1 if errors else 0


if __name__ == "__main__":
    sys.exit(main())
