"""Дискретно-событийная модель очереди заданий на вычислительном кластере."""
import csv
from heapq import heapreplace
from pathlib import Path
from random import Random
from statistics import mean, quantiles

ROOT = Path(__file__).resolve().parent
RATES = (8, 12, 16, 20, 24, 28)
SERVERS = (2, 3, 4, 5, 6)
TRIALS = 60
HOURS = 8
TARGET = 5  # допустимое ожидание в минутах


def jobs(rate, seed):
    rng = Random(seed)
    arrival = 0
    while True:
        arrival += rng.expovariate(rate / 60)
        if arrival >= HOURS * 60:
            return
        yield arrival, rng.gammavariate(3, 2.5)


def simulate(batch, servers):
    available = [0.0] * servers
    for arrival, duration in batch:
        start = max(arrival, available[0])
        heapreplace(available, start + duration)
        yield start - arrival


def experiment():
    for rate in RATES:
        # Одни и те же задания во всех конфигурациях при заданной интенсивности.
        batches = [list(jobs(rate, 2026 + i)) for i in range(TRIALS)]
        for n in SERVERS:
            waits = [w for batch in batches for w in simulate(batch, n)]
            p95 = quantiles(waits, n=20, method="inclusive")[-1]
            yield rate, n, mean(waits), p95, 100 * mean(w <= TARGET for w in waits)


def heatmap(rows):
    svg = ['<svg xmlns="http://www.w3.org/2000/svg" width="760" height="420" viewBox="0 0 760 420">',
           '<rect width="760" height="420" fill="#f7f8fb" rx="14"/>',
           '<g fill="#283752" font-family="sans-serif" font-size="15" text-anchor="middle">',
           f'<text x="380" y="33" font-weight="bold" font-size="19">Доля заданий с ожиданием до {TARGET} мин, %</text>',
           '<text x="85" y="72">Заданий/ч</text>']
    for i, n in enumerate(SERVERS):
        svg.append(f'<text x="{214+116*i}" y="72">Узлов: {n}</text>')
    for i, rate in enumerate(RATES):
        svg.append(f'<text x="85" y="{114+51*i}">{rate}</text>')
    for rate, n, _, _, pct in rows:
        x = 160 + SERVERS.index(n) * 116
        y = 87 + RATES.index(rate) * 51
        color = "#146959" if pct >= 95 else "#c5e8e2" if pct >= 80 else "#ffdaac" if pct >= 50 else "#fec5bf"
        ink = "white" if pct >= 95 else "#283752"
        svg.append(f'<rect x="{x}" y="{y}" width="108" height="44" rx="6" fill="{color}"/>')
        svg.append(f'<text x="{x+54}" y="{y+28}" fill="{ink}">{pct:.1f}</text>')
    svg.append('</g></svg>')
    (ROOT / "queue_model.svg").write_text("\n".join(svg), encoding="utf-8")


def main():
    rows = list(experiment())
    heatmap(rows)
    with (ROOT / "queue_model.csv").open("w", newline="", encoding="utf-8") as file:
        csv.writer(file, lineterminator="\n").writerows([("jobs_per_hour", "nodes", "mean_wait", "p95_wait", "target_pct"), *rows])
    print("Задач/ч  " + "".join(f"{n:>7} уз." for n in SERVERS))
    summary = []
    for rate in RATES:
        group = [r for r in rows if r[0] == rate]
        print(f"{rate:>7}  " + "".join(f"{r[4]:>10.1f}%" for r in group))
        best = next((r for r in group if r[4] >= 95), None)
        if best:
            _, n, avg, p95, pct = best
            summary.append(f"| {rate} | {n} | {avg:.2f} | {p95:.2f} | {pct:.1f} % |")
        else:
            summary.append(f"| {rate} | > {max(SERVERS)} | — | — | — |")
    report = f"""# Сколько узлов нужно кластеру?

**Цель** — не менее 95 % заданий должны начать выполняться в течение {TARGET} минут.

![Доля заданий, уложившихся в норматив](queue_model.svg)

Тёмно-зелёные ячейки соответствуют цели. В каждой строке выбираем
первую подходящую конфигурацию слева направо.

## Минимальная конфигурация

| Заданий/ч | Узлов | Среднее, мин | P95, мин | В пределах цели |
|---:|---:|---:|---:|---:|
""" + "\n".join(summary) + f"""

## Методика

- Для каждой нагрузки смоделировано {TRIALS} смен по {HOURS} часов.
- Задания поступают по пуассоновскому процессу. Среднее время выполнения — 7,5 минуты.
- Очередь общая. Задание получает первый освободившийся узел.
- P95 показывает время ожидания, которое не превышают 95 % заданий.

> Модель начинает каждую смену с пустой очереди. При перегрузке она может
> недооценивать ожидание в кластере, который работает круглосуточно.

## Для проверки

Измените `TARGET` в `queue_model.py` на 10 и повторите запуск.
Сравните требуемое число узлов в двух версиях этого отчёта.
"""
    (ROOT / "queue_model.md").write_text(report, encoding="utf-8")
    print("Сохранены queue_model.md, queue_model.csv и queue_model.svg")


if __name__ == "__main__":
    main()
