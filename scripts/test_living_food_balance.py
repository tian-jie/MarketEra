import unittest

from living_food_balance import (BOT_COUNT, BUFFER_FRACTION, RATION_VALUE,
                                 SCENARIO_GRAIN_PER_HOUR, AGGRESSIVE_COUNT,
                                 CONSERVATIVE_COUNT, constant_demand_trial,
                                 hours_per_meal, strategy_trial,
                                 strategy_work_fraction, MIN_STOCK_DAYS,
                                 MAX_STOCK_DAYS)


class FoodBalanceTest(unittest.TestCase):
    def test_scenario_has_100_bots_and_200_residents(self):
        self.assertEqual(BOT_COUNT, 100)
        capacity, days = constant_demand_trial(200, SCENARIO_GRAIN_PER_HOUR)
        self.assertEqual(len(days), 70)
        self.assertEqual(days[0][:4], (200, 0, 0, 0))
        self.assertLessEqual(max(day[1] for day in days), capacity)

    def test_cold_start_builds_stock_then_stabilizes(self):
        target = int(200 * BUFFER_FRACTION)
        _, days = constant_demand_trial(200, SCENARIO_GRAIN_PER_HOUR)
        self.assertEqual(days[1][:4], (200, 217, 200, 17))
        self.assertEqual(days[2][:4], (200, 213, 200, target))
        self.assertTrue(all(day[:4] == (200, 200, 200, target)
                            for day in days[3:]))
        self.assertEqual(sum(demand - eaten for demand, _, eaten, _, _ in days), 200)

    def test_stock_is_conserved(self):
        _, days = constant_demand_trial(200, SCENARIO_GRAIN_PER_HOUR)
        stock = 0
        for demand, delivery, eaten, remaining, _ in days:
            self.assertEqual(stock + delivery, eaten + remaining)
            self.assertLessEqual(eaten, demand)
            stock = remaining

    def test_capacity_uses_five_hours_per_grain(self):
        capacity, _ = constant_demand_trial(200, SCENARIO_GRAIN_PER_HOUR)
        self.assertEqual(hours_per_meal(SCENARIO_GRAIN_PER_HOUR), 11.025)
        self.assertEqual(capacity, 217)

    def test_strategy_splits_100_bots_and_tracks_price(self):
        self.assertEqual((AGGRESSIVE_COUNT, CONSERVATIVE_COUNT), (50, 50))
        capacity, rows = strategy_trial()
        self.assertGreater(capacity, 200)
        self.assertEqual(rows[0][0:4], (200, 0, 0, 0))
        self.assertGreater(rows[0][4], RATION_VALUE)
        self.assertTrue(all(row[4] >= 0 for row in rows))

    def test_strategy_uses_10_to_30_day_inventory_band(self):
        capacity, rows = strategy_trial()
        stock = 0
        for demand, delivery, eaten, closing, price, _, _, _, planned in rows:
            stock = closing
            self.assertGreaterEqual(stock, 0)
            self.assertLessEqual(stock, demand * MAX_STOCK_DAYS)
        self.assertEqual(MIN_STOCK_DAYS, 10)
        self.assertEqual(MAX_STOCK_DAYS, 30)

    def test_strategy_stock_is_conserved_and_low_price_reduces_work(self):
        _, rows = strategy_trial()
        stock = 0
        for demand, delivery, eaten, closing, price, _, _, _, planned in rows:
            self.assertEqual(stock + delivery, eaten + closing)
            stock = closing
        low = strategy_work_fraction(RATION_VALUE * 0.9, 0.2, 0, 0)
        normal = strategy_work_fraction(RATION_VALUE, 0, 0, 0)
        high = strategy_work_fraction(RATION_VALUE * 1.2, 0.2, 2, 4)
        self.assertLess(low, normal)
        self.assertGreaterEqual(high, normal)
