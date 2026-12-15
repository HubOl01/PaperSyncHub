"""Модель суточной нагрузки. Запуск без внешних библиотек, Python 3.9+."""
import csv
from math import exp
from pathlib import Path
from random import Random
from statistics import mean, quantiles

ROOT = Path(__file__).resolve().parent
DAYS = 90
EVENING_PEAK = 42


def simulate():
    rng = Random(87)
    for day in range(DAYS):
        scale = (0.82 if day % 7 >= 5 else 1) * rng.uniform(0.9, 1.1)
        for hour in range(24):
            morning = 28 * exp(-((hour - 8) / 2.4) ** 2)
            evening = EVENING_PEAK * exp(-((hour - 19) / 3) ** 2)
            yield day + 1, hour, round(scale * (24 + morning + evening) + rng.gauss(0, 2), 2)


def summarize(data):
    for hour in range(24):
        sample = [kw for _, h, kw in data if h == hour]
        limits = quantiles(sample, n=20, method="inclusive")
        yield hour, mean(sample), limits[0], limits[-1]


def draw(rows):
    # Координаты общей шкалы для среднего и обеих границ интервала.
    top = 10 * (int(max(row[3] for row in rows) / 10) + 1)

    def xy(hour, value):
        return f"{62 + 30 * hour},{290 - value * 220 / top:.1f}"

    def series(col, source):
        return " ".join(xy(row[0], row[col]) for row in source)

    svg = ['<svg xmlns="http://www.w3.org/2000/svg" width="800" height="350" viewBox="0 0 800 350">',
           '<rect width="800" height="350" rx="14" fill="#f5f6fc"/>',
           '<g font-family="sans-serif" font-size="14" fill="#394265">',
           '<text x="50" y="36" font-size="19" font-weight="bold">Средняя нагрузка, кВт</text>',
           '<text x="535" y="36">Полоса · от 5 до 95 %</text>']
    for i in range(5):
        y = 290 - 55 * i
        svg.append(f'<path d="M62 {y}H752" stroke="#d4daea"/>')
        svg.append(f'<text x="49" y="{y + 5}" text-anchor="end">{top*i/4:g}</text>')
    for hour in range(0, 24, 3):
        svg.append(f'<text x="{62 + hour*30}" y="318" text-anchor="middle">{hour:02}:00</text>')
    area = series(2, rows) + " " + series(3, reversed(rows))
    svg.append(f'<polygon points="{area}" fill="#c6cef9"/>')
    svg.append(f'<polyline points="{series(1, rows)}" stroke="#5145cb" stroke-width="4" fill="none"/>')
    svg.append('</g></svg>')
    (ROOT / "energy.svg").write_text("\n".join(svg), encoding="utf-8")


def main():
    data = list(simulate())
    rows = list(summarize(data))
    with (ROOT / "energy.csv").open("w", newline="", encoding="utf-8") as file:
        csv.writer(file, lineterminator="\n").writerows([("day", "hour", "kW"), *data])
    draw(rows)
    peak, power, _, _ = max(rows, key=lambda row: row[1])
    print(f"Пик в {peak:02}:00 · {power:.1f} кВт   |   {len(data)} наблюдений")
    table = ["| Час | Среднее, кВт | P05 | P95 |", "|---|---:|---:|---:|"]
    for hour, avg, lo, hi in rows:
        print(f"{hour:02}:00  {avg:5.1f}  " + "█" * round(avg / 2))
        table.append(f"| {hour:02}:00 | {avg:.1f} | {lo:.1f} | {hi:.1f} |")
    report = f"""# Суточный профиль энергопотребления

За **{DAYS} дней** модель сгенерировала {len(data)} почасовых наблюдений.
Максимум средней нагрузки пришёлся на **{peak:02}:00** и составил **{power:.1f} кВт**.

![Средняя нагрузка и разброс по дням](energy.svg)

## Как читать график

Линия показывает среднее для каждого часа. Полоса охватывает центральные
90 % модельных значений. В выходные базовый уровень нагрузки снижен на 18 %.

## Эксперимент

В файле `energy.py` измените `EVENING_PEAK` с 42 на 15, запустите расчёт
и заново откройте отчёт. В какой час теперь приходится максимум?

## Почасовая статистика

""" + "\n".join(table)
    (ROOT / "energy.md").write_text(report + "\n", encoding="utf-8")
    print("Сохранены energy.md, energy.csv и energy.svg")


if __name__ == "__main__":
    main()
