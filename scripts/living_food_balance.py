"""Offline food-chain capacity model; does not use the live matching engine."""

from math import ceil, floor

BOT_COUNT = 100
STARTING_GOLD = 3_000
HOURS_PER_BOT = 2
BASELINE_VALUE = 10.25
BUFFER_FRACTION = 0.15
SURGE_START = 11
TRIAL_RESIDENTS = 200
SCENARIO_GRAIN_PER_HOUR = 1 / 5
POPULATION_SWEEP = (200,)
POPULATION_SURGE_DAYS = 14
POPULATION_GRAIN_RATE = 6
PRODUCTION_MAX_RATIO = 1.1
RATION_VALUE = 10.25
AGGRESSIVE_COUNT = 50
CONSERVATIVE_COUNT = 50
MIN_STOCK_DAYS = 10
MAX_STOCK_DAYS = 30
def strategy_work_fraction(price, deviation, aggressive_streak, conservative_streak):
    if price > RATION_VALUE:
        aggressive = AGGRESSIVE_COUNT * (1 + 1.5 * deviation)
        conservative = CONSERVATIVE_COUNT * (
            1 + 0.8 * deviation if conservative_streak >= 4 else 1
        )
        if aggressive_streak < 2:
            return min(1.0, (aggressive + conservative) / BOT_COUNT) * 0.25
        return min(1.0, (aggressive + conservative) / BOT_COUNT)
    if price < RATION_VALUE:
        return min(1.0, (AGGRESSIVE_COUNT * (1 - 0.6 * deviation)
                         + CONSERVATIVE_COUNT * (1 - 0.3 * deviation)) / BOT_COUNT)
    return 1.0


def funding_runway(daily_meals, ration_fee, tool_fee=10):
    daily_sink = daily_meals * (ration_fee + tool_fee / 100)
    return BOT_COUNT * STARTING_GOLD / daily_sink


def hours_per_meal(grain_per_hour):
    tool_hours = 1 / 6 + 1 / 3 + 2
    return 1 + 2 / grain_per_hour + tool_hours / 100


def run(residents, grain_per_hour, shocks=False, *, hours_per_bot=HOURS_PER_BOT,
        surge_days=3, max_daily_output_increase=None, total_days=60, cold_start=False,
        production_max_ratio=None):
    demand_per_day = residents
    capacity = (floor(demand_per_day * production_max_ratio)
                if production_max_ratio is not None
                else floor(BOT_COUNT * hours_per_bot / hours_per_meal(grain_per_hour)))
    target = floor(demand_per_day * BUFFER_FRACTION)
    stock, delivery = (0, 0) if cold_start else (target, min(demand_per_day, capacity))
    days = []
    dip_start = max(21, SURGE_START + surge_days)
    for day in range(1, total_days + 1):
        demand = demand_per_day
        if shocks and SURGE_START <= day < SURGE_START + surge_days:
            demand = demand_per_day * 14 // 10
        elif shocks and dip_start <= day < dip_start + 3:
            demand = demand_per_day * 8 // 10
        available = stock + delivery
        eaten = min(available, demand)
        stock = available - eaten
        # Pressure indicator calibrated around replacement value, not a trade price.
        pressure = (demand + target - available) / demand_per_day if demand_per_day else 0
        signal = BASELINE_VALUE * (1 + 0.5 * max(-1, min(1, pressure)))
        planned = min(capacity, max(0, demand + target - stock))
        if max_daily_output_increase is not None:
            planned = min(planned, delivery + max_daily_output_increase)
        days.append((demand, delivery, eaten, stock, signal))
        delivery = planned
    return capacity, days


def surge_unmet(days, surge_days=3):
    start = SURGE_START - 1
    return sum(demand - eaten for demand, _, eaten, _, _ in days[start:start + surge_days])


def seven_day_trial():
    demand = TRIAL_RESIDENTS
    daily_increase = ceil((demand * 14 // 10 - demand) / 7)
    return run(demand, 6, shocks=True, hours_per_bot=6, surge_days=10,
               max_daily_output_increase=daily_increase)


def population_trial(residents):
    daily_increase = ceil((residents * 14 // 10 - residents) / 7)
    return run(residents, POPULATION_GRAIN_RATE, shocks=True, hours_per_bot=24,
               surge_days=POPULATION_SURGE_DAYS, max_daily_output_increase=daily_increase, total_days=70)


def constant_demand_trial(residents, grain_per_hour=POPULATION_GRAIN_RATE):
    return run(residents, grain_per_hour, hours_per_bot=24, total_days=70, cold_start=True)


def strategy_trial(residents=200, grain_per_hour=1 / 5, total_days=70):
    capacity = floor(BOT_COUNT * 24 / hours_per_meal(grain_per_hour))
    min_stock = residents * MIN_STOCK_DAYS
    max_stock = residents * MAX_STOCK_DAYS
    stock = 0
    delivery = 0
    aggressive_streak = conservative_streak = 0
    rows = []
    for day in range(1, total_days + 1):
        demand = residents
        available = stock + delivery
        stock_days = available / demand
        if stock_days < MIN_STOCK_DAYS:
            deviation = min(1.0, (MIN_STOCK_DAYS - stock_days) / (MIN_STOCK_DAYS - 1))
            price = RATION_VALUE * (1 + 0.8 * deviation)
        elif stock_days > MAX_STOCK_DAYS:
            deviation = min(1.0, (stock_days - MAX_STOCK_DAYS) / MAX_STOCK_DAYS)
            price = RATION_VALUE * (1 - 0.5 * deviation)
        else:
            deviation = 0
            price = RATION_VALUE

        aggressive_streak = aggressive_streak + 1 if price > RATION_VALUE * 1.08 else 0
        conservative_streak = conservative_streak + 1 if price > RATION_VALUE * 1.15 else 0

        needed = max(0, max_stock - available)
        work_fraction = strategy_work_fraction(
            price, deviation, aggressive_streak, conservative_streak
        )

        if available >= max_stock:
            work_needed = 0
        elif available >= min_stock and price >= RATION_VALUE:
            work_needed = needed
        else:
            work_needed = needed
        planned = min(capacity, work_needed, floor(capacity * work_fraction))
        # The day 1 cold start has no previous delivery; subsequent batches arrive next day.
        eaten = min(available, demand)
        closing_stock = available - eaten
        rows.append((demand, delivery, eaten, closing_stock, price, deviation,
                     aggressive_streak, conservative_streak, planned))
        stock = closing_stock
        delivery = planned
    return capacity, rows


def print_population_sweep():
    print("\n70-day population sweep (food-chain hours vary with output, up to 24 h/bot/day)")
    print("residents  demand  produced  unmet  surge unmet    fed%  base h  mean h  peak h  catch-up  production fees G (5 / 2)")
    hours_per_ration = hours_per_meal(POPULATION_GRAIN_RATE)
    for residents in POPULATION_SWEEP:
        _, days = population_trial(residents)
        demand = sum(day[0] for day in days)
        output = sum(day[1] for day in days)
        eaten = sum(day[2] for day in days)
        peak = max(day[1] for day in days)
        start = SURGE_START - 1
        surge = days[start:start + POPULATION_SURGE_DAYS]
        catch_up = next((offset for offset, (need, delivered, *_)
                         in enumerate(surge) if delivered >= need), None)
        base_hours = residents * hours_per_ration / BOT_COUNT
        mean_hours = output * hours_per_ration / (BOT_COUNT * len(days))
        peak_hours = peak * hours_per_ration / BOT_COUNT
        print(f"{residents:>9,} {demand:>8,} {output:>9,} {demand - eaten:>7,} "
              f"{surge_unmet(days, POPULATION_SURGE_DAYS):>12,} "
              f"{100 * eaten / demand:>6.2f} {base_hours:>7.2f} {mean_hours:>7.2f} {peak_hours:>7.2f} "
              f"{str(catch_up) if catch_up is not None else 'not met':>9} "
              f"{output * 5.1:>12,.1f} / {output * 2.1:,.1f}")


def main():
    print(f"Initial robot pool: {BOT_COUNT:,} x {STARTING_GOLD:,} G")
    print(f"Fee-only cash runway at {TRIAL_RESIDENTS:,} meals/day: {funding_runway(TRIAL_RESIDENTS, 5):.1f} days")
    print("residents  grain/h  capacity  baseline unmet/day  shock unmet  signal range")
    for residents in (0, 1_000, TRIAL_RESIDENTS, 1_500, 2_000):
        for rate in (6, 8):
            capacity, steady = run(residents, rate)
            _, shock = run(residents, rate, shocks=True)
            baseline_unmet = steady[-1][0] - steady[-1][2]
            shock_unmet = surge_unmet(shock)
            signals = [day[4] for day in shock]
            print(f"{residents:>9} {rate:>8} {capacity:>9} {baseline_unmet:>19} "
                  f"{shock_unmet:>11}  {min(signals):.2f}–{max(signals):.2f}")

    print(f"\n6 grain/hour, {TRIAL_RESIDENTS:,} residents")
    print(f"hours/bot  capacity  spare at {TRIAL_RESIDENTS:,}/day  shock unmet")
    for hours in (2, 6, 8, 12):
        capacity, days = run(TRIAL_RESIDENTS, 6, shocks=True, hours_per_bot=hours)
        print(f"{hours:>9} {capacity:>9} {capacity - days[0][0]:>19} {surge_unmet(days):>12}")

    _, days = seven_day_trial()
    print("\nSustained shock with staged expansion")
    print("day  demand  delivery  unmet")
    for day, (demand, delivery, eaten, _, _) in enumerate(days, 1):
        if SURGE_START <= day < SURGE_START + 10:
            print(f"{day:>3} {demand:>7} {delivery:>9} {demand - eaten:>6}")
    print(f"Total surge unmet: {surge_unmet(days, 10):,}")
    print_population_sweep()
    for rate in (POPULATION_GRAIN_RATE, 0.5):
        print(f"\n70-day cold start, constant demand, {rate:g} grain/hour")
        for residents in (1_250, 5_000):
            capacity, days = constant_demand_trial(residents, rate)
            print(f"{residents:,} residents, daily capacity {capacity:,}: "
                  "demand, delivery, eaten, closing stock (days 1–3)")
            for day, row in enumerate(days[:3], 1):
                print(day, *row[:4])
            print(f"70-day unmet: {sum(demand - eaten for demand, _, eaten, _, _ in days):,}")


if __name__ == "__main__":
    main()
