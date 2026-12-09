#!/usr/bin/env python3
"""
Confere o piso de cobertura de testes de cada pacote, a partir do relatório Cobertura do coverlet.

O piso geral é de 85% de linhas e de ramos. Os pacotes de regra de negócio (validações, objetos de valor, entidades,
DTOs, segurança e o pipeline do mediador) têm um piso mais alto, na tabela HIGHER. O alvo é sempre 100%: o piso só
impede que a cobertura caia sem ninguém ver.

As linhas são contadas por arquivo e por número, e não por classe, para que um método assíncrono ou um iterador (que o
compilador transforma em outra classe) não conte a mesma linha duas vezes. Os ramos de uma linha são contados por
método: dois métodos na mesma linha (um lambda e o método que o declara, se o coverlet os separar) somam os ramos de
cada um, e os cobertos de um método nunca passam do total dele. Entre relatórios, vale a maior cobertura de cada linha e
de cada método. Um arquivo compartilhado, compilado dentro de vários pacotes, conta em cada um deles.

O CI executa este script depois dos testes; localmente:

  dotnet test --project Tooark.Tests/Tooark.Tests.csproj -- --coverlet --coverlet-output-format cobertura \\
    --results-directory TestResults
  python scripts/check-coverage.py "TestResults/coverage.cobertura*.xml"
"""

import glob
import re
import sys
import xml.etree.ElementTree as ET

# Piso geral, em percentual de linhas e de ramos
DEFAULT = (85.0, 85.0)

# Pacotes de regra de negócio, com piso mais alto: (linhas, ramos)
HIGHER = {
    "Tooark.Attributes": (95.0, 90.0),
    "Tooark.Dtos": (95.0, 90.0),
    "Tooark.Entities": (95.0, 90.0),
    "Tooark.Entities.EntityFrameworkCore": (95.0, 90.0),
    "Tooark.Enums": (95.0, 90.0),
    "Tooark.Exceptions": (95.0, 90.0),
    "Tooark.Mediator": (95.0, 90.0),
    "Tooark.Mediator.Abstractions": (95.0, 90.0),
    "Tooark.Mediator.Caching": (95.0, 90.0),
    "Tooark.Mediator.EntityFrameworkCore": (95.0, 90.0),
    "Tooark.Notifications": (95.0, 90.0),
    "Tooark.Securities": (95.0, 90.0),
    "Tooark.Utils": (95.0, 90.0),
    "Tooark.Validations": (95.0, 90.0),
    "Tooark.ValueObjects": (95.0, 90.0),
}


def read(paths):
    """
    Lê os relatórios e devolve, por pacote e por arquivo, as linhas e os ramos com a maior cobertura vista.

    As linhas ficam por número, com o maior número de execuções. Os ramos ficam por número e por método (classe, nome e
    assinatura), com o par (cobertos, total) de maior cobertura entre os relatórios.
    """
    packages = {}

    for path in paths:
        for package in ET.parse(path).getroot().iter("package"):
            files = packages.setdefault(package.get("name"), {})

            for cls in package.iter("class"):
                data = files.setdefault(cls.get("filename").replace("\\", "/"), {"lines": {}, "branches": {}})

                # Só o <lines> de cada método: o <lines> da classe repete as mesmas linhas, sem dizer de qual método
                for method in cls.findall("./methods/method"):
                    key = (cls.get("name"), method.get("name"), method.get("signature"))

                    for line in method.findall("./lines/line"):
                        number = int(line.get("number"))
                        data["lines"][number] = max(data["lines"].get(number, 0), int(line.get("hits")))
                        match = re.search(r"\((\d+)/(\d+)\)", line.get("condition-coverage") or "")

                        if line.get("branch", "").lower() == "true" and match:
                            covered, total = int(match.group(1)), int(match.group(2))
                            methods = data["branches"].setdefault(number, {})
                            previous_covered, previous_total = methods.get(key, (0, total))
                            total = max(previous_total, total)
                            methods[key] = (min(max(previous_covered, covered), total), total)

    return packages


def branch_pairs(files):
    """Devolve os pares (cobertos, total) de cada método em cada linha dos arquivos."""
    return [pair for data in files.values() for methods in data["branches"].values() for pair in methods.values()]


def rate(covered, total):
    """Percentual coberto; sem nada a cobrir, 100%."""
    return 100.0 * covered / total if total else 100.0


def main():
    # O console do Windows nem sempre é UTF-8, e as mensagens têm acentos
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")

    patterns = sys.argv[1:] or ["TestResults/coverage.cobertura*.xml"]
    paths = sorted({path for pattern in patterns for path in glob.glob(pattern)})

    if not paths:
        print(f"ERRO: nenhum relatório de cobertura encontrado em {', '.join(patterns)}.")
        return 1

    failures = []
    total_lines = total_hit = total_branches = total_taken = 0

    for name, files in sorted(read(paths).items()):
        lines = sum(len(data["lines"]) for data in files.values())
        hit = sum(1 for data in files.values() for hits in data["lines"].values() if hits > 0)
        pairs = branch_pairs(files)
        branches = sum(total for _, total in pairs)
        taken = sum(covered for covered, _ in pairs)
        line_floor, branch_floor = HIGHER.get(name, DEFAULT)
        line_rate, branch_rate = rate(hit, lines), rate(taken, branches)
        ok = line_rate >= line_floor and branch_rate >= branch_floor

        print(
            f"{'ok  ' if ok else 'FALHA'} {name:40} linhas {line_rate:5.1f}% (piso {line_floor:.0f}%)"
            f"  ramos {branch_rate:5.1f}% (piso {branch_floor:.0f}%)"
        )

        if not ok:
            failures.append(name)

        total_lines, total_hit = total_lines + lines, total_hit + hit
        total_branches, total_taken = total_branches + branches, total_taken + taken

    print(f"Total: linhas {rate(total_hit, total_lines):.1f}%, ramos {rate(total_taken, total_branches):.1f}%.")

    if failures:
        print(f"ERRO: cobertura abaixo do piso em {len(failures)} pacote(s): {', '.join(failures)}.")
        return 1

    print("OK: todos os pacotes estão no piso de cobertura ou acima dele.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
