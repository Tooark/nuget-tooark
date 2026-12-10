"""Gera o site de documentação do Tooark (GitHub Pages) a partir dos READMEs dos pacotes.

O conteúdo não é escrito duas vezes: cada página de pacote é o README do pacote, com os ajustes que o site
pede (links do GitHub viram links entre páginas, o sumário e o bloco final saem, porque o site tem navegação
e rodapé próprios). Só a página inicial e a introdução da API são escritas à mão, em docs/<idioma>/.

Saída em docs/_site/: inglês na raiz e português em pt-BR/, cada um com a própria busca.

Uso:
  python docs/build.py            # gera o site
  python docs/build.py --no-api   # sem a referência de API (mais rápido, para revisar texto)
  python docs/build.py --check    # só confere se todo pacote empacotável está em um grupo (o CI roda)

Requer o docfx do manifesto de ferramentas (dotnet tool restore).
"""
import hashlib
import html
import json
import re
import shutil
import subprocess
import sys
import textwrap
import urllib.parse
import urllib.request
from datetime import datetime, timezone
from html.parser import HTMLParser
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DOCS = ROOT / "docs"
OBJ = DOCS / "obj"
SITE = DOCS / "_site"
BASE_URL = "https://tooark.com/nuget-tooark"
REPO = "https://github.com/Tooark/nuget-tooark"
BLOB = f"{REPO}/blob/main"
TREE = f"{REPO}/tree/main"
NUGET_INDEX = "https://api.nuget.org/v3/index.json"
NUGET_OWNER = "Tooark"

LANGS = {
    "en": {
        "readme": "README.md",
        "out": SITE,
        "base_url": BASE_URL,
        "nav": {"home": "Home", "packages": "Packages", "api": "API"},
        "api_button": "API reference",
        "downloads": "downloads",
        "downloads_stat": "Downloads",
        "downloads_title": "Total downloads on nuget.org as of {date}",
        "units": [(1_000_000, "M"), (1_000, "k")],
        "decimal": ".",
        "tagline": "Modular building blocks for .NET",
        "overview": "Overview",
        "overview_sections": ["📖 About", "🔧 Installation", "⚙️ Strict configuration", "📦 Packages"],
    },
    "pt-BR": {
        "readme": "README.pt-BR.md",
        "out": SITE / "pt-BR",
        "base_url": f"{BASE_URL}/pt-BR",
        "nav": {"home": "Início", "packages": "Pacotes", "api": "API"},
        "api_button": "Referência da API",
        "downloads": "downloads",
        "downloads_stat": "Downloads",
        "downloads_title": "Total de downloads no nuget.org em {date}",
        "units": [(1_000_000, " mi"), (1_000, " mil")],
        "decimal": ",",
        "tagline": "Blocos modulares para .NET",
        "overview": "Visão geral",
        "overview_sections": ["📖 Sobre o Projeto", "🔧 Instalação", "⚙️ Configuração estrita", "📦 Pacotes"],
    },
}

# Grupos da navegação e da página inicial. Todo projeto empacotável precisa estar em um grupo: o build falha
# quando um pacote novo fica de fora, como o check da lista de publicação.
GROUPS = [
    ({"en": "Aggregator", "pt-BR": "Agregador"}, ["Tooark"]),
    ({"en": "Foundation", "pt-BR": "Fundação"}, [
        "Tooark.Notifications", "Tooark.Exceptions", "Tooark.Validations", "Tooark.Attributes", "Tooark.Enums",
        "Tooark.Utils", "Tooark.Extensions", "Tooark.Dtos", "Tooark.Entities", "Tooark.ValueObjects",
        "Tooark.Entities.EntityFrameworkCore",
    ]),
    ({"en": "Web", "pt-BR": "Web"}, ["Tooark.AspNetCore", "Tooark.Sanitizers", "Tooark.Http"]),
    ({"en": "Cache", "pt-BR": "Cache"}, ["Tooark.Caching", "Tooark.Caching.Distributed"]),
    ({"en": "Security", "pt-BR": "Segurança"}, ["Tooark.Securities", "Tooark.Securities.OpenId"]),
    ({"en": "Cloud", "pt-BR": "Nuvem"}, [
        "Tooark.Storage", "Tooark.Storage.Aws", "Tooark.Storage.Gcp",
        "Tooark.Secrets", "Tooark.Secrets.Aws", "Tooark.Secrets.Gcp", "Tooark.Secrets.Vault",
    ]),
    ({"en": "Media", "pt-BR": "Mídia"}, ["Tooark.Media.Image", "Tooark.Media.Video"]),
    ({"en": "Observability", "pt-BR": "Observabilidade"}, ["Tooark.Observability"]),
    ({"en": "Mediator", "pt-BR": "Mediator"}, [
        "Tooark.Mediator.Abstractions", "Tooark.Mediator", "Tooark.Mediator.EntityFrameworkCore",
        "Tooark.Mediator.Caching",
    ]),
]

# Seções dos READMEs que o site não repete: o sumário (o site tem o "Neste artigo") e o bloco final (vai
# para o rodapé e para a página inicial).
DROP_SECTIONS = {
    "Contents", "Conteúdo", "Contributing", "Contribuindo", "Help & Security", "Ajuda & Segurança",
    "Support", "Apoie", "License", "Licença",
}

FENCE = re.compile(r"^\s*(```|~~~)")

# Textos da interface do template em português. O template só traz o inglês; as chaves são as do token.json
# do template default do DocFX.
TOKENS_PT = {
    "inThisArticle": "Neste artigo", "nextArticle": "Próximo", "prevArticle": "Anterior",
    "backToTop": "Voltar ao topo", "themeLight": "Claro", "themeDark": "Escuro", "themeAuto": "Automático",
    "changeTheme": "Mudar o tema", "copy": "Copiar", "downloadPdf": "Baixar PDF", "tocFilter": "Filtrar por título",
    "tocToggleButton": "Mostrar / ocultar o sumário", "search": "Buscar", "searchResults": "Resultados da busca por",
    "searchResultsCount": "{count} resultados para \"{query}\"", "searchNoResults": "Nenhum resultado para \"{query}\"",
    "pageFirst": "Primeira", "pagePrev": "Anterior", "pageNext": "Próxima", "pageLast": "Última",
    "note": "Observação", "warning": "Aviso", "tip": "Dica", "important": "Importante", "caution": "Cuidado",
    "namespacesInSubtitle": "Namespaces", "classesInSubtitle": "Classes", "structsInSubtitle": "Structs",
    "interfacesInSubtitle": "Interfaces", "enumsInSubtitle": "Enums", "delegatesInSubtitle": "Delegates",
    "constructorsInSubtitle": "Construtores", "fieldsInSubtitle": "Campos", "propertiesInSubtitle": "Propriedades",
    "methodsInSubtitle": "Métodos", "eventsInSubtitle": "Eventos", "operatorsInSubtitle": "Operadores",
    "eiisInSubtitle": "Implementações explícitas de interface", "membersInSubtitle": "Membros",
    "improveThisDoc": "Editar esta página", "viewSource": "Ver o código", "inheritance": "Herança",
    "derived": "Derivados", "inheritedMembers": "Membros herdados", "package": "Pacote", "namespace": "Namespace",
    "assembly": "Assembly", "syntax": "Sintaxe", "overrides": "Sobrescreve", "implements": "Implementa",
    "remarks": "Comentários", "examples": "Exemplos", "seealso": "Veja também", "declaration": "Declaração",
    "parameters": "Parâmetros", "typeParameters": "Parâmetros de tipo", "type": "Tipo", "name": "Nome",
    "description": "Descrição", "returns": "Retorna", "fieldValue": "Valor do campo",
    "propertyValue": "Valor da propriedade", "eventType": "Tipo do evento", "exceptions": "Exceções",
    "condition": "Condição", "extensionMethods": "Métodos de extensão",
}


def run(*args, cwd=None):
    print("$", " ".join(str(a) for a in args), flush=True)
    subprocess.run([str(a) for a in args], cwd=cwd or ROOT, check=True)


def page(package):
    return f"{package.lower()}.md"


def packable_projects():
    out = subprocess.run(["git", "ls-files", "*.csproj"], cwd=ROOT, capture_output=True, text=True, check=True)
    names = set()
    for rel in out.stdout.split():
        if "<IsPackable>false</IsPackable>" not in (ROOT / rel).read_text(encoding="utf-8"):
            names.add(Path(rel).stem)
    return names


def check_groups():
    grouped = [p for _, packages in GROUPS for p in packages]
    missing = packable_projects() - set(grouped)
    unknown = set(grouped) - packable_projects()
    if missing or unknown or len(grouped) != len(set(grouped)):
        sys.exit(f"GROUPS desatualizado: fora dos grupos {sorted(missing)}, sem projeto {sorted(unknown)}")


def split_title(title):
    """'⚙️ Configuration' -> 'Configuration' (o ícone é a primeira palavra quando não tem letra nem dígito)."""
    first, _, rest = title.partition(" ")
    return rest if rest and not any(c.isalnum() for c in first) else title


def fix_anchor(fragment):
    # O DocFX descarta o seletor de variação (U+FE0F) dos títulos com ⚙️ e ⚠️; o GitHub o mantém na âncora.
    return fragment.replace("️", "")


def rewrite_links(text, lang):
    """Troca os links do GitHub para páginas do site no mesmo idioma; o resto continua apontando para o GitHub."""
    readme = LANGS[lang]["readme"]

    def to_package(m):
        package, file, fragment = m.group(1), m.group(2), m.group(3) or ""
        if file != readme:
            return m.group(0)  # README do outro idioma: continua no GitHub
        return f"{page(package)}{fix_anchor(fragment)})"

    text = re.sub(re.escape(BLOB) + r"/(Tooark(?:\.[A-Za-z]+)*)/(README(?:\.pt-BR)?\.md)(#[^)\s]+)?\)",
                  to_package, text)
    text = re.sub(re.escape(TREE) + r"/(Tooark(?:\.[A-Za-z]+)*)/?\)",
                  lambda m: f"{page(m.group(1))})" if (ROOT / m.group(1) / readme).exists()
                  and m.group(1) != "Tooark.Tests" else m.group(0), text)
    text = re.sub(re.escape(BLOB) + r"/" + re.escape(readme) + r"(#[^)\s]+)?\)",
                  lambda m: f"overview.md{fix_anchor(m.group(1) or '')})", text)
    # Âncoras dentro da própria página.
    return re.sub(r"\]\((#[^)\s]+)\)", lambda m: f"]({fix_anchor(m.group(1))})", text)


def sections(lines):
    """Divide em (preâmbulo, [(título, linhas)]) pelas seções ##, ignorando blocos de código."""
    preamble, result, current, in_fence = [], [], None, False
    for line in lines:
        if FENCE.match(line):
            in_fence = not in_fence
        if not in_fence and line.startswith("## "):
            current = (line[3:].strip(), [])
            result.append(current)
            continue
        (current[1] if current else preamble).append(line)
    return preamble, result


def clean(lines):
    """Tira os separadores --- e as linhas em branco repetidas, fora dos blocos de código."""
    out, in_fence = [], False
    for line in lines:
        if FENCE.match(line):
            in_fence = not in_fence
        if not in_fence and (line.strip() == "---" or (not line.strip() and out and not out[-1].strip())):
            continue
        out.append(line)
    while out and not out[-1].strip():
        out.pop()
    return out


def package_page(package, lang):
    text = (ROOT / package / LANGS[lang]["readme"]).read_text(encoding="utf-8")
    preamble, secs = sections(text.split("\n"))
    # O seletor de idioma e o link para o próprio site só fazem sentido no GitHub e no NuGet.
    preamble = [l for l in preamble if not l.startswith(
        ("🌍 **Languages:**", "🌍 **Idiomas:**", "📖 **Docs:**", "📖 **Documentação:**"))]
    body = list(preamble)
    for title, lines in secs:
        if split_title(title) in DROP_SECTIONS:
            continue
        body += ["", f"## {title}", *lines]
    source = f"{BLOB}/{package}/{LANGS[lang]['readme']}"
    description = re.sub(r"\*\*|`", "", summary(package, lang))
    front = ["---", f"title: {package}", f"description: {json.dumps(description, ensure_ascii=False)}", "---", ""]
    edit = {"en": "Source of this page", "pt-BR": "Fonte desta página"}[lang]
    footer = ["", f"> [!NOTE]", f"> {edit}: [`{package}/{LANGS[lang]['readme']}`]({source})"]
    return "\n".join(front + clean([rewrite_links(l, lang) for l in body]) + footer) + "\n"


def overview_page(lang):
    cfg = LANGS[lang]
    text = (ROOT / cfg["readme"]).read_text(encoding="utf-8")
    _, secs = sections(text.split("\n"))
    body = [f"# {cfg['overview']}", ""]
    for title, lines in secs:
        if title in cfg["overview_sections"]:
            body += ["", f"## {title}", *lines]
    out = []
    for line in clean(body):
        cells = [c.strip() for c in line.strip().strip("|").split("|")] if line.startswith("|") else []
        if len(cells) == 4:
            # Tabela de pacotes: sem as colunas de badge (img.shields.io, que a CSP do tooark.com não libera) e
            # com o nome como link para a página do pacote.
            name, install = cells[0], cells[3]
            m = re.fullmatch(r"`(Tooark(?:\.[A-Za-z]+)*)`", name)
            if m:
                name = f"[`{m.group(1)}`]({page(m.group(1))})"
            line = f"| {name} | {install} |"
        out.append(rewrite_links(line, lang))
    return "\n".join(out) + "\n"


def summary(package, lang):
    """Primeira frase do README, para o cartão da página inicial e a descrição da página."""
    text = (ROOT / package / LANGS[lang]["readme"]).read_text(encoding="utf-8")
    para = []
    for line in text.split("\n")[1:]:
        if not line.strip():
            if para:
                break
            continue
        para.append(line.strip())
    sentence = " ".join(para)
    sentence = re.sub(r"\[([^\]]+)\]\([^)]+\)", r"\1", sentence)
    cut = re.search(r"(?<=[.:])\s", sentence)
    if cut and cut.start() > 40:
        sentence = sentence[: cut.start()].rstrip(":") + ("." if sentence[cut.start() - 1] == ":" else "")
    if len(sentence) > 190:
        sentence = sentence[:190].rsplit(" ", 1)[0] + "…"
    return sentence


_DOWNLOADS = None

# Ícone de download dos cartões (seta para a bandeja). SVG em linha: a CSP do tooark.com não deixa buscar
# imagem em outro domínio, e um arquivo a mais por um traço não compensa.
DOWNLOAD_ICON = ('<svg class="tk-card-icon" viewBox="0 0 16 16" width="14" height="14" fill="none" stroke="currentColor" '
                 'stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">'
                 '<path d="M8 2v8M4.5 6.5 8 10l3.5-3.5M2.5 13.5h11"/></svg>')


def download_counts():
    """Total de downloads de cada pacote no nuget.org, consultado no build.

    O site não pode buscar isso no navegador: a CSP do tooark.com para este caminho só libera connect-src 'self'.
    Então o número entra no HTML e envelhece até o próximo deploy; o workflow do Pages roda também agendado para
    isso. O endereço da busca vem do índice de serviços do NuGet, como o protocolo pede. Qualquer falha (rede,
    formato, tempo esgotado) devolve um dicionário vazio e os cartões saem sem o número: a contagem é um enfeite,
    e a documentação nunca deixa de ser publicada por causa dela.
    """
    global _DOWNLOADS
    if _DOWNLOADS is not None:
        return _DOWNLOADS
    _DOWNLOADS = {}
    try:
        def get(url):
            request = urllib.request.Request(url, headers={"User-Agent": "tooark-docs-build"})
            with urllib.request.urlopen(request, timeout=20) as response:
                return json.load(response)

        searches = list(dict.fromkeys(
            r["@id"] for r in get(NUGET_INDEX)["resources"] if r["@type"] == "SearchQueryService"))
        query = urllib.parse.urlencode({"q": f"owner:{NUGET_OWNER}", "take": 200, "prerelease": "false",
                                        "semVerLevel": "2.0.0"})
        # O NuGet tem mais de uma réplica da busca, e elas não são atualizadas ao mesmo tempo: a primeira da lista
        # pode estar milhares de downloads atrás do que o nuget.org mostra. Como a contagem só cresce, vale o maior
        # valor de cada pacote entre as réplicas que responderem.
        failures = []
        for search in searches:
            try:
                data = get(f"{search}?{query}")["data"]
            except Exception as error:  # noqa: BLE001 - uma réplica fora do ar não tira o número das outras
                failures.append(f"{urllib.parse.urlsplit(search).netloc}: {error}")
                continue
            for item in data:
                _DOWNLOADS[item["id"]] = max(_DOWNLOADS.get(item["id"], 0), int(item["totalDownloads"]))
        if failures and len(failures) == len(searches):
            raise RuntimeError("; ".join(failures))
        print(f"Downloads do nuget.org: {len(_DOWNLOADS)} pacotes, {sum(_DOWNLOADS.values())} no total.", flush=True)
    except Exception as error:  # noqa: BLE001 - qualquer falha só tira o número dos cartões
        _DOWNLOADS = {}
        print(f"AVISO: não consegui ler os downloads do nuget.org ({error}); os cartões saem sem o número.",
              flush=True)
    return _DOWNLOADS


def compact(number, lang):
    """12345 -> '12.3k' (en) ou '12,3 mil' (pt-BR); abaixo de mil, o número inteiro.

    O valor é truncado, e não arredondado: 195622 sai como '195 mil', nunca como '196 mil'. Um contador que mostra
    mais do que o nuget.org parece errado para quem compara os dois.
    """
    cfg = LANGS[lang]
    for size, suffix in cfg["units"]:
        if number >= size:
            tenths = number * 10 // size
            text = str(tenths // 10) if tenths >= 1000 or tenths % 10 == 0 else f"{tenths // 10}.{tenths % 10}"
            return text.replace(".", cfg["decimal"]) + suffix
    return str(number)


def downloads_meta(package, lang):
    """Linha de downloads do cartão; vazia para um pacote ainda não publicado ou sem a consulta."""
    count = download_counts().get(package)
    if not count:
        return ""
    cfg = LANGS[lang]
    title = cfg["downloads_title"].format(date=datetime.now(timezone.utc).strftime("%Y-%m-%d"))
    return (f'<span class="tk-card-meta" title="{html.escape(title)}">{DOWNLOAD_ICON}'
            f'{compact(count, lang)} {cfg["downloads"]}</span>')


def downloads_stat(lang):
    """Total de downloads de todos os pacotes, para os números do topo; vazio sem a consulta."""
    counts = download_counts()
    total = sum(counts.get(package, 0) for _, packages in GROUPS for package in packages)
    if not total:
        return ""
    return (f'<div class="tk-stat"><span class="tk-stat-value">{compact(total, lang)}</span>'
            f'<span class="tk-stat-label">{LANGS[lang]["downloads_stat"]}</span></div>')


def breakable(name):
    """Ponto de quebra depois de cada ponto: um nome longo (Tooark.Mediator.EntityFrameworkCore) quebra entre os
    segmentos, em vez de vazar do cartão."""
    return name.replace(".", ".<wbr>")


def inline_html(markdown):
    out = html.escape(markdown, quote=False)
    out = re.sub(r"\*\*(.+?)\*\*", r"<strong>\1</strong>", out)
    return re.sub(r"`([^`]+)`", r"<code>\1</code>", out)


def cards(lang):
    blocks = []
    for names, packages in GROUPS:
        items = "\n".join(
            f'<a class="tk-card" href="packages/{page(package)}">'
            f'<span class="tk-card-title">{breakable(package)}</span>'
            f'<span class="tk-card-text">{inline_html(summary(package, lang))}</span>'
            f'{downloads_meta(package, lang)}</a>'
            for package in packages
        )
        blocks.append(f'<section class="tk-group">\n<h2>{names[lang]} <span class="tk-count">{len(packages)}</span>'
                      f'</h2>\n<div class="tk-grid">\n{items}\n</div>\n</section>')
    return "\n".join(blocks)


def version():
    return re.search(r"<Version>([^<]+)</Version>", (ROOT / "Directory.Build.props").read_text("utf-8")).group(1)


def target_frameworks():
    """Alvos dos pacotes, lidos do Directory.Build.props: ['net10.0'] (ou ['net8.0', 'net10.0'] com
    TargetFrameworks). Nem a página inicial nem a referência da API os escrevem à mão, para a troca de alvos de uma
    major não deixar o site desatualizado."""
    props = (ROOT / "Directory.Build.props").read_text("utf-8")
    targets = re.search(r"<TargetFrameworks?>([^<]+)</TargetFrameworks?>", props).group(1)
    return [t.strip() for t in targets.split(";") if t.strip()]


def frameworks():
    """Os alvos como a página inicial os mostra: ['.NET 10']."""
    return [f".NET {t.removeprefix('net').split('.')[0]}" for t in target_frameworks()]


def language_count():
    """Idiomas em que as mensagens dos pacotes são traduzidas (os recursos padrão do Tooark.Extensions)."""
    return len(list((ROOT / "Tooark.Extensions" / "Resources").glob("*.default.json")))


def release_notes():
    """Notas da versão atual; sem o arquivo (versão subiu antes das notas), a lista de releases."""
    notes = f"Notes/v{version()}.md"
    return f"{BLOB}/{notes}" if (ROOT / notes).exists() else f"{REPO}/releases"


def landing(text, lang, with_api):
    """Preenche os marcadores da página inicial com o que o repositório diz no momento do build."""
    targets = frameworks()
    api = f'<a class="tk-button" href="api/index.md">{LANGS[lang]["api_button"]}</a>' if with_api else ""
    values = {
        "packages": cards(lang),
        "version": version(),
        "frameworks": " · ".join(targets),
        "framework-count": str(len(targets)),
        "package-count": str(sum(len(packages) for _, packages in GROUPS)),
        "language-count": str(language_count()),
        "downloads-stat": downloads_stat(lang),
        "release-notes": release_notes(),
        "api-button": api,
    }
    for key, value in values.items():
        text = text.replace(f"<!-- tooark:{key} -->", value)
    left = re.findall(r"<!-- tooark:[a-z-]+ -->", text)
    if left:
        sys.exit(f"Marcadores sem valor na página inicial ({lang}): {sorted(set(left))}")
    return text


def yaml_toc(items, indent=0):
    out = []
    pad = " " * indent
    for item in items:
        out.append(f"{pad}- name: {json.dumps(item['name'], ensure_ascii=False)}")
        for key in ("href", "homepage"):
            if key in item:
                out.append(f"{pad}  {key}: {item[key]}")
        if "items" in item:
            out.append(f"{pad}  items:")
            out += yaml_toc(item["items"], indent + 2)
    return out


def docfx_config(lang, with_api):
    cfg = LANGS[lang]
    labels = {
        "en": {"license": "BSD 3-Clause License", "releases": "Releases", "security": "Security",
               "sponsor": "Sponsor"},
        "pt-BR": {"license": "Licença BSD 3-Clause", "releases": "Versões", "security": "Segurança",
                  "sponsor": "Apoie"},
    }[lang]
    links = [
        ("https://tooark.com", "tooark.com"),
        (REPO, "GitHub"),
        ("https://www.nuget.org/profiles/Tooark", "NuGet"),
        (f"{REPO}/releases", labels["releases"]),
        (f"{BLOB}/SECURITY.md", labels["security"]),
        (f"{BLOB}/LICENSE", labels["license"]),
        ("https://github.com/sponsors/paulosfjunior", labels["sponsor"]),
    ]
    footer = (f'<span class="tk-footer-brand">Tooark<small>{cfg["tagline"]} · v{version()}</small></span>'
              '<span class="tk-footer-links">'
              + "".join(f'<a href="{href}">{text}</a>' for href, text in links) + "</span>")
    content = ["*.md", "toc.yml", "packages/*.md", "packages/toc.yml"]
    if with_api:
        content += ["api/*.md", "api/*.yml"]
    return {
        "build": {
            "content": [{"files": content}],
            "resource": [{"files": ["images/**"]}],
            "template": ["default", "modern", "template"],
            "output": "_site",
            "sitemap": {"baseUrl": cfg["base_url"], "changefreq": "weekly"},
            "globalMetadata": {
                "_appName": "Tooark",
                "_appTitle": "Tooark",
                "_appLogoPath": "images/tooark.svg",
                "_appFaviconPath": "images/favicon.svg",
                "_appFooter": footer,
                "_lang": lang,
                "_enableSearch": True,
                "_disableContribution": True,
                "_noindex": False,
            },
        }
    }


def api_metadata():
    """Gera os YAML da API uma vez, a partir dos projetos empacotáveis (docs XML em português)."""
    meta = OBJ / "metadata"
    shutil.rmtree(meta, ignore_errors=True)
    meta.mkdir(parents=True)
    projects = sorted(packable_projects())
    config = {
        "metadata": [{
            "src": [{"src": "../../..", "files": [f"{p}/{p}.csproj" for p in projects]}],
            "dest": "api",
            "properties": {"TargetFramework": target_frameworks()[-1]},
            "namespaceLayout": "flattened",
            "memberLayout": "samePage",
            "enumSortOrder": "declaringOrder",
        }]
    }
    (meta / "docfx.json").write_text(json.dumps(config, indent=2), encoding="utf-8")
    run("dotnet", "tool", "run", "docfx", "metadata", meta / "docfx.json")
    if not list((meta / "api").glob("*.yml")):
        sys.exit("docfx metadata não gerou a API: confira o log acima")
    return meta / "api"


def build_lang(lang, api_dir):
    cfg = LANGS[lang]
    work = OBJ / lang
    shutil.rmtree(work, ignore_errors=True)
    shutil.copytree(DOCS / lang, work)
    shutil.copytree(DOCS / "template", work / "template")
    if lang == "pt-BR":
        (work / "template" / "token.json").write_text(json.dumps(TOKENS_PT, ensure_ascii=False, indent=2),
                                                     encoding="utf-8")
    (work / "images").mkdir(exist_ok=True)
    shutil.copy(ROOT / "Media" / "tooark.svg", work / "images" / "tooark.svg")
    shutil.copy(ROOT / "Media" / "favicon.svg", work / "images" / "favicon.svg")

    index = landing((work / "index.md").read_text(encoding="utf-8"), lang, bool(api_dir))
    (work / "index.md").write_text(index, encoding="utf-8")

    packages = work / "packages"
    packages.mkdir()
    (packages / "overview.md").write_text(overview_page(lang), encoding="utf-8")
    toc = [{"name": cfg["overview"], "href": "overview.md"}]
    for names, group in GROUPS:
        for package in group:
            (packages / page(package)).write_text(package_page(package, lang), encoding="utf-8")
        toc.append({"name": names[lang], "items": [{"name": p, "href": page(p)} for p in group]})
    (packages / "toc.yml").write_text("\n".join(yaml_toc(toc)) + "\n", encoding="utf-8")

    nav = [{"name": cfg["nav"]["home"], "href": "index.md"},
           {"name": cfg["nav"]["packages"], "href": "packages/", "homepage": "packages/overview.md"}]
    if api_dir:
        shutil.copytree(api_dir, work / "api", dirs_exist_ok=True)
        nav.append({"name": cfg["nav"]["api"], "href": "api/", "homepage": "api/index.md"})
    else:
        shutil.rmtree(work / "api", ignore_errors=True)
    (work / "toc.yml").write_text("\n".join(yaml_toc(nav)) + "\n", encoding="utf-8")

    (work / "docfx.json").write_text(json.dumps(docfx_config(lang, bool(api_dir)), indent=2, ensure_ascii=False),
                                     encoding="utf-8")
    run("dotnet", "tool", "run", "docfx", "build", work / "docfx.json", "--warningsAsErrors")
    fit_csp(work / "_site")
    # Os source maps do JavaScript do template só servem para depurar o próprio template: fora do site.
    shutil.copytree(work / "_site", cfg["out"], dirs_exist_ok=True, ignore=shutil.ignore_patterns("*.map"))


class HtmlScan(HTMLParser):
    """Lê uma página com o tokenizador do html.parser, da biblioteca padrão, e não com regex. Tag e atributo em
    qualquer caixa, atributo com aspas duplas, simples ou sem aspas e fechamento como </script > ou
    </SCRIPT x="y"> são reconhecidos, que são os furos de regex que o py/bad-tag-filter do CodeQL aponta. O
    html.parser se aproxima do tokenizador do navegador sem ser igual a ele: o que ele não fecha cai em
    "script sem fechamento" e falha o build.

    - inline: os <script> sem src, como (início da tag de abertura, fim dela, início da de fechamento, fim dela).
    - problems: o que fere a CSP e não tem conserto aqui (handler inline, imagem de outro domínio), mais um
      <script> sem fechamento, que deixaria o resto da página fora da conferência.
    """

    def __init__(self, text):
        super().__init__(convert_charrefs=False)
        self.inline = []
        self.problems = []
        self._text = text
        self._lines = [0]  # onde cada linha começa: o getpos() dá (linha, coluna) e só conta \n como quebra
        for line in text.split("\n"):
            self._lines.append(self._lines[-1] + len(line) + 1)
        self._script = None
        self.feed(text)
        self.close()
        if self._script:
            self.problems.append("script sem fechamento")

    def _offset(self):
        line, column = self.getpos()
        return self._lines[line - 1] + column

    def handle_starttag(self, tag, attrs):
        names = [name for name, _ in attrs]  # o html.parser já entrega tag e atributos em minúsculas
        self.problems += [f"handler inline ({name}=)" for name in names if name.startswith("on")]
        if tag == "img":
            src = next((value for name, value in attrs if name == "src"), None) or ""
            if re.match(r"\s*(https?:)?//", src, re.I):
                self.problems.append(f"imagem externa {src.strip()}")
        if tag == "script":
            start = self._offset()
            self._script = (start, start + len(self.get_starttag_text()), "src" in names)

    # O navegador ignora a barra de <script/>: o script fica aberto até o </script>. Em <img/> não muda nada.
    def handle_startendtag(self, tag, attrs):
        self.handle_starttag(tag, attrs)

    def handle_endtag(self, tag):
        if tag == "script" and self._script:
            start, body, has_src = self._script
            self._script = None
            if not has_src:
                close = self._offset()
                self.inline.append((start, body, close, self._text.index(">", close) + 1))


def fit_csp(site):
    """Ajusta a saída do DocFX à CSP do tooark.com (script-src 'self', img-src 'self' data:), que o Cloudflare
    aplica ao domínio inteiro: script inline, handler inline e imagem de outro domínio são bloqueados.

    - O script inline do template (o que aplica o tema antes da pintura) vira um arquivo em public/, carregado
      no mesmo ponto do <head>, sem async: o tema continua aplicado antes da primeira pintura.
    - Os toc.html são do template antigo (o moderno lê o toc.json) e trazem um onkeypress inline: saem.
    - O AnchorJS só injeta o @font-face da fonte em data: (font-src bloqueia) quando não acha um
      <style class="anchorjs"> no <head>; um vazio é inserido, e as regras dele estão no main.css.
    - Depois dos ajustes, cada página é lida de novo e o build falha se sobrar qualquer uma dessas três coisas.
    - Achar e conferir as tags é com o HtmlScan, não com regex.
    """
    for toc in site.rglob("toc.html"):
        toc.unlink()
    scripts = {}
    for page in site.rglob("*.html"):
        text = page.read_text(encoding="utf-8")
        prefix = "../" * (len(page.relative_to(site).parts) - 1)
        new = text
        # Do último para o primeiro: trocar um script não mexe na posição dos que vêm antes dele.
        for start, body, close, end in reversed(HtmlScan(text).inline):
            script = text[body:close]
            name = f"tk-inline-{hashlib.sha256(script.encode('utf-8')).hexdigest()[:12]}.js"
            scripts[name] = script
            attrs = text[start + len("<script"):body - 1]
            new = new[:start] + f'<script{attrs} src="{prefix}public/{name}"></script>' + new[end:]
        if "</head>" in new and 'class="anchorjs"' not in new:
            new = new.replace("</head>", '  <style class="anchorjs"></style>\n  </head>', 1)
        if new != text:
            page.write_text(new, encoding="utf-8")
    for name, body in scripts.items():
        (site / "public" / name).write_text(textwrap.dedent(body).strip() + "\n", encoding="utf-8")

    problems = []
    for page in site.rglob("*.html"):
        scan = HtmlScan(page.read_text(encoding="utf-8"))
        where = page.relative_to(site).as_posix()
        if scan.inline:
            problems.append(f"{where}: script inline")
        problems += [f"{where}: {problem}" for problem in dict.fromkeys(scan.problems)]
    if problems:
        sys.exit("A saída fere a CSP do tooark.com:\n  " + "\n  ".join(problems[:30]))


def main():
    check_groups()
    if "--check" in sys.argv:
        print("OK: todos os projetos empacotáveis estão nos grupos do site.")
        return
    with_api = "--no-api" not in sys.argv
    shutil.rmtree(SITE, ignore_errors=True)
    api_dir = api_metadata() if with_api else None
    for lang in LANGS:
        build_lang(lang, api_dir)
    print(f"Site gerado em {SITE}")


if __name__ == "__main__":
    main()
