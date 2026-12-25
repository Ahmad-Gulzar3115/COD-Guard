using CODGuard.Core.Constants;
using CODGuard.Core.Entities;
using CODGuard.Core.Enums;
using CODGuard.Core.Helpers;
using CODGuard.Core.Options;
using CODGuard.Core.Risk;
using CODGuard.Core.Rules;
using Microsoft.EntityFrameworkCore;

namespace CODGuard.Infrastructure.Data;

/// <summary>
/// Demo orders for an EMPTY database, so the dashboards and reports have something real to show.
///
/// About 150 orders over the last 30 days are "played forward" one by one in time order, following the
/// same rules the app enforces: agent calls (R3), stock reservation (R9), risk score from the shared
/// RiskCalculator (R8), high-risk advance/override before dispatch, riders who cover the area (R4),
/// at most two delivery attempts (R6) and a dispute for every refusal (R7). Any step that would happen
/// after "now" is simply not taken, so recent orders are naturally still Pending, Confirmed or out for delivery.
///
/// A fixed random seed makes the data identical on every reset (dates move with today's date).
/// Writes go through EF Core entities only (no raw SQL).
/// </summary>
public static class DemoOrderSeeder
{
    public const int RandomSeed = 414;

    public sealed record Settings(RiskOptions Risk, BusinessOptions Business, DisputeOptions Disputes, DateTime NowUtc)
    {
        /// <summary>Random orders; 6 "ordered twice" duplicates and 4 scripted orders for the demo customer are added.</summary>
        public int RandomOrders { get; init; } = 140;
        public int Days { get; init; } = 30;
    }

    /// <returns>Number of orders added; 0 when the database already has orders or lacks staff/areas/products.</returns>
    public static async Task<int> SeedAsync(AppDbContext db, Settings settings)
    {
        if (await db.Orders.AnyAsync())
        {
            return 0;
        }

        var world = await World.LoadAsync(db);
        if (world.Agents.Count == 0 || world.Coverage.Count == 0 || world.Products.Count == 0)
        {
            return 0;
        }

        var orders = new Generator(world, settings).Generate();
        db.Orders.AddRange(orders);
        await db.SaveChangesAsync();
        return orders.Count;
    }

    // ------------------------------------------------------------------ what already exists

    private sealed class World
    {
        public List<Product> Products { get; private init; } = new();
        /// <summary>Areas that at least one rider covers (orders elsewhere could never be dispatched).</summary>
        public List<(Area Area, string City)> Areas { get; private init; } = new();
        /// <summary>AreaId → rider ids, in user-name order so the data does not depend on random GUIDs.</summary>
        public Dictionary<int, List<string>> Coverage { get; private init; } = new();
        public List<string> Agents { get; private init; } = new();
        /// <summary>The rider whose refusals customers often deny (rider2 in the demo), or null.</summary>
        public string? CarelessRiderId { get; private init; }
        /// <summary>The customer with a login (Zainab), or null.</summary>
        public Customer? LoginCustomer { get; private init; }

        public static async Task<World> LoadAsync(AppDbContext db)
        {
            var coverage = await (
                from ra in db.RiderAreas
                join u in db.Users on ra.RiderUserId equals u.Id
                orderby ra.AreaId, u.UserName
                select new { ra.AreaId, ra.RiderUserId }).ToListAsync();

            var coveredIds = coverage.Select(c => c.AreaId).ToHashSet();
            var areas = await db.Areas.Include(a => a.City).OrderBy(a => a.City.Name).ThenBy(a => a.Name).ToListAsync();

            return new World
            {
                Products = await db.Products.Where(p => p.IsActive).OrderBy(p => p.Sku).ToListAsync(),
                Areas = areas.Where(a => coveredIds.Contains(a.Id)).Select(a => (a, a.City.Name)).ToList(),
                Coverage = coverage.GroupBy(c => c.AreaId).ToDictionary(g => g.Key, g => g.Select(c => c.RiderUserId).ToList()),
                Agents = await (
                    from u in db.Users
                    join ur in db.UserRoles on u.Id equals ur.UserId
                    join r in db.Roles on ur.RoleId equals r.Id
                    where r.Name == Roles.Agent
                    orderby u.UserName
                    select u.Id).ToListAsync(),
                CarelessRiderId = await db.Users
                    .Where(u => u.UserName == "rider2@" + DbSeeder.DemoDomain)
                    .Select(u => u.Id)
                    .FirstOrDefaultAsync(),
                LoginCustomer = await db.Customers.Where(c => c.UserId != null).OrderBy(c => c.Id).FirstOrDefaultAsync(),
            };
        }
    }

    // ------------------------------------------------------------------ plans

    /// <summary>How the agent's calls go. FinalCall null = every call unreachable (R3 auto-cancel).</summary>
    private sealed record CallPlan(int Unreachable, VerificationOutcome? FinalCall, string? Note = null);

    /// <summary>How delivery goes. Fake = the rider marked Refused but the customer was home.</summary>
    private sealed record DeliveryPlan(
        DeliveryOutcome First,
        bool Fake,
        DisputeResponse FirstAnswer,
        bool Reattempt,
        DeliveryOutcome Second,
        DisputeResponse SecondAnswer);

    /// <summary>Fixed delays (hours) for the scripted demo-customer orders; null = random.</summary>
    private sealed record Timing(double? Assign = null, double? CallGap = null, double? Dispatch = null, double? Attempt = null);

    private sealed class Slot
    {
        public required Customer Customer { get; init; }
        public required Area Area { get; init; }
        public required string AddressLine { get; init; }
        public required string Landmark { get; init; }
        public required DateTime CreatedAt { get; init; }
        public required OrderSource Source { get; init; }
        public required List<(Product Product, int Quantity)> Items { get; init; }
        public bool PaysAdvance { get; init; }
        public CallPlan? Calls { get; set; }
        /// <summary>Confirmed but not yet sent: the Dispatch page always has something to show.</summary>
        public bool HoldDispatch { get; set; }
        public DeliveryPlan? Delivery { get; init; }
        public Timing Timing { get; init; } = new();
        public string OrderNo { get; set; } = string.Empty;
    }

    private sealed record Home(Area Area, string AddressLine, string Landmark);

    // ------------------------------------------------------------------ generator

    private sealed class Generator
    {
        private static readonly string[] FirstNames =
        {
            "Ali", "Ahmed", "Hassan", "Bilal", "Fahad", "Imran", "Kamran", "Naveed", "Saad", "Waqas", "Zeeshan", "Asad",
            "Ayesha", "Fatima", "Hina", "Mahnoor", "Mehwish", "Nida", "Rabia", "Saba", "Sadia", "Sana", "Iqra", "Amna",
        };
        private static readonly string[] LastNames =
        {
            "Khan", "Ahmed", "Malik", "Butt", "Sheikh", "Chaudhry", "Qureshi", "Siddiqui", "Mirza", "Abbasi",
            "Javed", "Rana", "Hashmi", "Raza", "Akhtar", "Baig",
        };
        private static readonly string[] Prefixes = { "0300", "0301", "0302", "0312", "0321", "0333", "0335", "0345", "0346" };
        private static readonly string[] Landmarks =
        {
            "Near Jamia Masjid", "Opposite Imtiaz Store", "Behind Government School", "Near Allied Bank",
            "Next to Fazal Pharmacy", "Near park main gate", "Opposite PSO petrol pump", "Near Bilal Masjid",
            "Behind Al-Fatah", "Near Total petrol pump",
        };
        private static readonly string[] GenuineRefusals =
        {
            "Customer refused at the door", "Customer said they no longer need it",
            "Customer wanted to open the parcel before paying", "Customer did not have cash",
        };
        private static readonly string[] FakeRefusals = { "Customer refused at the door", "Customer not available at the address" };
        private static readonly string[] DenialComments =
        {
            "I was at home, nobody came.", "The rider never called me.", "I waited all day. Please send it again.",
            "No one rang the bell.",
        };
        private static readonly string[] CancelNotes =
        {
            "Customer changed their mind.", "Customer found it cheaper elsewhere.", "Customer says they did not place this order.",
            "Customer wants a different size.",
        };
        private static readonly Dictionary<string, int> AreaWeights = new()
        {
            ["Gulberg"] = 14, ["DHA"] = 12, ["Johar Town"] = 13, ["Model Town"] = 10, ["Iqbal Town"] = 11,
            ["Clifton"] = 9, ["Gulshan-e-Iqbal"] = 9, ["North Nazimabad"] = 7, ["Saddar"] = 12, ["PECHS"] = 6,
        };
        private const string HighReturnArea = "Saddar";

        private readonly World _w;
        private readonly Settings _s;
        private readonly Random _rng = new(RandomSeed);
        private readonly List<Order> _done = new();
        private readonly Dictionary<Customer, Home> _homes = new();
        private DateTime Now => _s.NowUtc;

        public Generator(World w, Settings s)
        {
            _w = w;
            _s = s;
        }

        public List<Order> Generate()
        {
            // Room for the reservations below; the shop ends with roughly its listed stock.
            foreach (var p in _w.Products)
            {
                p.Stock += 60;
            }

            var customers = MakeCustomers(42);
            var slots = new List<Slot>();

            for (var i = 0; i < _s.RandomOrders; i++)
            {
                var customer = customers[_rng.Next(customers.Count)];
                slots.Add(MakeSlot(customer, RandomTime(), plan: null));
            }

            // R1: a few customers order the same item twice; the agent cancels the second one on the call.
            var olderSlots = slots.Where(x => x.CreatedAt < Now.AddDays(-3)).ToList();
            for (var i = 0; i < 6 && olderSlots.Count > 0; i++)
            {
                var original = olderSlots[_rng.Next(olderSlots.Count)];
                olderSlots.Remove(original);
                slots.Add(new Slot
                {
                    Customer = original.Customer,
                    Area = original.Area,
                    AddressLine = original.AddressLine,
                    Landmark = original.Landmark,
                    CreatedAt = original.CreatedAt.AddMinutes(_rng.Next(30, 300)),
                    Source = original.Source,
                    Items = new() { original.Items[0] },
                    Calls = new CallPlan(0, VerificationOutcome.Cancelled, "Customer ordered the same item twice by mistake; kept the earlier order."),
                });
            }

            // The three newest random orders that are a few hours old were confirmed and wait for dispatch.
            foreach (var held in slots.Where(x => x.Calls is null && x.CreatedAt < Now.AddHours(-6))
                         .OrderByDescending(x => x.CreatedAt).Take(3))
            {
                held.Calls = new CallPlan(0, VerificationOutcome.Confirmed);
                held.HoldDispatch = true;
            }

            slots.AddRange(ScriptedForLoginCustomer());

            // Order numbers in time order, numbered per (UTC) day like OrderService does.
            slots.Sort((a, b) => a.CreatedAt.CompareTo(b.CreatedAt));
            foreach (var day in slots.GroupBy(x => x.CreatedAt.Date))
            {
                var n = 0;
                foreach (var slot in day)
                {
                    slot.OrderNo = $"CG-{slot.CreatedAt:yyMMdd}-{++n:D4}";
                }
            }

            foreach (var slot in slots)
            {
                _done.Add(Play(slot));
            }

            return _done;
        }

        // ---------------------------------------------------------- one order, played forward in time

        private Order Play(Slot slot)
        {
            var deliveryCharge = _s.Business.DefaultDeliveryCharge;
            var order = new Order
            {
                OrderNo = slot.OrderNo,
                Customer = slot.Customer,
                AreaId = slot.Area.Id,
                Area = slot.Area,
                AddressLine = slot.AddressLine,
                Landmark = slot.Landmark,
                Source = slot.Source,
                Status = OrderStatus.Pending,
                DeliveryCharge = deliveryCharge,
                CreatedAt = slot.CreatedAt,
            };
            foreach (var (product, quantity) in slot.Items)
            {
                order.Items.Add(new OrderItem { Product = product, ProductId = product.Id, Quantity = quantity, UnitPrice = product.Price });
            }
            order.Total = order.Items.Sum(i => i.Quantity * i.UnitPrice) + deliveryCharge;
            order.AdvancePaid = slot.PaysAdvance ? deliveryCharge : 0m;

            // 1. Admin gives it to an agent.
            var t = slot.CreatedAt.AddHours(slot.Timing.Assign ?? _rng.Next(10, 60) / 60.0);
            if (t > Now)
            {
                return Scored(order);
            }
            order.AssignedAgentId = _w.Agents[_rng.Next(_w.Agents.Count)];

            // 2. Verification calls (R3: max attempts, the last unreachable one cancels).
            var calls = slot.Calls ?? RandomCalls();
            var maxCalls = _s.Business.MaxVerificationAttempts;
            var unreachable = Math.Min(calls.Unreachable, maxCalls);
            for (var i = 0; i < unreachable; i++)
            {
                t = t.AddHours(slot.Timing.CallGap ?? 1 + _rng.NextDouble() * 3);
                if (t > Now)
                {
                    return Scored(order);
                }
                AddCall(order, VerificationOutcome.Unreachable, null, t);
                if (order.VerificationAttempts.Count >= maxCalls)
                {
                    order.Status = OrderStatus.Cancelled;
                    return Scored(order);
                }
            }

            t = t.AddHours(slot.Timing.CallGap ?? 1 + _rng.NextDouble() * 3);
            if (t > Now)
            {
                return Scored(order);
            }

            if (calls.FinalCall == VerificationOutcome.Cancelled || !Reserve(order))
            {
                AddCall(order, VerificationOutcome.Cancelled,
                    calls.FinalCall == VerificationOutcome.Cancelled
                        ? calls.Note ?? CancelNotes[_rng.Next(CancelNotes.Length)]
                        : "Product out of stock; customer informed.", t);
                order.Status = OrderStatus.Cancelled;
                return Scored(order);
            }

            AddCall(order, VerificationOutcome.Confirmed, null, t);
            order.Status = OrderStatus.Confirmed;
            Scored(order); // R8 after verification, as VerificationService does

            // 3. Dispatch. High-risk parcels need the delivery charge in advance or an override note (R8).
            var dispatchAt = t.AddHours(slot.Timing.Dispatch ?? 4 + _rng.NextDouble() * 16);
            if (dispatchAt > Now || slot.HoldDispatch)
            {
                return order;
            }
            if (order.RiskLevel == RiskLevel.High && order.AdvancePaid < order.DeliveryCharge)
            {
                var r = _rng.NextDouble();
                if (r < 0.3)
                {
                    order.Status = OrderStatus.Cancelled;
                    order.OverrideNote = "Cancelled by admin: high risk and the customer would not pay the delivery charge in advance.";
                    Restore(order);
                    return order;
                }
                if (r < 0.75)
                {
                    order.AdvancePaid = order.DeliveryCharge; // sent by JazzCash/Easypaisa
                }
                else
                {
                    order.OverrideNote = "Known customer; owner confirmed the order by phone.";
                }
            }

            var riders = _w.Coverage[order.AreaId];
            var rider = riders[_rng.Next(riders.Count)];
            order.AssignedRiderId = rider;
            order.Status = OrderStatus.Dispatched;

            // 4. Delivery attempts (R6) with a dispute for every refusal (R7).
            var plan = slot.Delivery ?? RandomDelivery(order, rider);
            var first = dispatchAt.AddHours(slot.Timing.Attempt ?? 3 + _rng.NextDouble() * 6);
            if (first > Now)
            {
                return order;
            }

            AddDelivery(order, rider, plan.First, plan.Fake, plan.FirstAnswer, first);
            if (plan.First == DeliveryOutcome.Delivered)
            {
                order.Status = OrderStatus.Delivered;
                return order;
            }

            if (plan.First == DeliveryOutcome.Refused && !plan.Reattempt)
            {
                // Not reattempted: the maintenance job returns it once the reattempt window has passed.
                if (Now >= first.AddHours(_s.Disputes.ReattemptWindowHours))
                {
                    order.Status = OrderStatus.Returned;
                    Restore(order);
                }
                return order;
            }

            var second = plan.First == DeliveryOutcome.Refused
                ? first.AddHours(Math.Min(_s.Disputes.ReattemptWindowHours - 1, 16 + _rng.NextDouble() * 7))
                : first.AddHours(18 + _rng.NextDouble() * 10);
            if (second > Now)
            {
                return order; // still out: shows on the admin's reattempt alerts
            }

            // After a disputed refusal the admin gives the parcel to another rider when one covers the area.
            var secondRider = plan.Fake && riders.Count > 1 ? riders.First(x => x != rider) : rider;
            order.AssignedRiderId = secondRider;
            AddDelivery(order, secondRider, plan.Second, false, plan.SecondAnswer, second);
            order.Status = DeliveryRules.Next(plan.Second, 2, _s.Business.MaxDeliveryAttempts);
            if (order.Status == OrderStatus.Returned)
            {
                Restore(order);
            }
            return order;
        }

        // ---------------------------------------------------------- random choices

        private CallPlan RandomCalls()
        {
            var r = _rng.NextDouble();
            var unreachable = r < 0.6 ? 0 : r < 0.8 ? 1 : r < 0.92 ? 2 : 3;
            var final = _rng.NextDouble() < 0.12 ? VerificationOutcome.Cancelled : VerificationOutcome.Confirmed;
            return new CallPlan(unreachable, unreachable >= 3 ? null : final);
        }

        private DeliveryPlan RandomDelivery(Order order, string rider)
        {
            var isHighReturnArea = order.Area.Name == HighReturnArea;
            var careless = rider == _w.CarelessRiderId;

            var refuse = isHighReturnArea ? 0.65 : 0.12;
            if (careless) refuse += 0.2;
            refuse += order.RiskLevel switch { RiskLevel.High => 0.1, RiskLevel.Medium => 0.05, _ => 0 };

            var r = _rng.NextDouble();
            var first = r < refuse ? DeliveryOutcome.Refused
                : r < refuse + 0.06 ? DeliveryOutcome.Rescheduled
                : DeliveryOutcome.Delivered;

            var fake = first == DeliveryOutcome.Refused && _rng.NextDouble() < (careless ? 0.6 : 0.12);
            var firstAnswer = fake
                ? (_rng.NextDouble() < 0.85 ? DisputeResponse.CustomerDeniedRefusal : DisputeResponse.Expired)
                : GenuineAnswer();
            var reattempt = fake ? _rng.NextDouble() < 0.85 : _rng.NextDouble() < (isHighReturnArea ? 0.15 : 0.4);
            var second = _rng.NextDouble() < (fake ? 0.85 : first == DeliveryOutcome.Rescheduled ? 0.85 : 0.5)
                ? DeliveryOutcome.Delivered
                : DeliveryOutcome.Refused;

            return new DeliveryPlan(first, fake, firstAnswer, reattempt, second, GenuineAnswer());
        }

        /// <summary>A real refusal: the customer usually admits it or ignores the link.</summary>
        private DisputeResponse GenuineAnswer()
        {
            var r = _rng.NextDouble();
            return r < 0.55 ? DisputeResponse.CustomerConfirmedRefusal
                : r < 0.93 ? DisputeResponse.Expired
                : DisputeResponse.CustomerDeniedRefusal;
        }

        // ---------------------------------------------------------- building blocks

        private void AddCall(Order order, VerificationOutcome outcome, string? notes, DateTime at) =>
            order.VerificationAttempts.Add(new VerificationAttempt
            {
                AttemptNo = order.VerificationAttempts.Count + 1,
                AgentId = order.AssignedAgentId!,
                Outcome = outcome,
                Notes = notes,
                AttemptedAt = at,
            });

        private void AddDelivery(Order order, string rider, DeliveryOutcome outcome, bool fake, DisputeResponse answer, DateTime at)
        {
            var attempt = new DeliveryAttempt
            {
                AttemptNo = order.DeliveryAttempts.Count + 1,
                RiderId = rider,
                Outcome = outcome,
                AttemptedAt = at,
                Reason = outcome switch
                {
                    DeliveryOutcome.Refused => fake ? FakeRefusals[_rng.Next(FakeRefusals.Length)] : GenuineRefusals[_rng.Next(GenuineRefusals.Length)],
                    DeliveryOutcome.Rescheduled => "Customer asked to come tomorrow",
                    _ => null,
                },
            };

            if (outcome == DeliveryOutcome.Refused)
            {
                // Same token rules as the app: random token, only its hash stored. Nobody holds these links;
                // the admin's "Send link" button issues a fresh one for a pending dispute.
                var expires = at.AddHours(_s.Disputes.TokenValidHours);
                var dispute = new RefusalDispute { TokenHash = DisputeToken.Create().Hash, ExpiresAt = expires };
                var answerAt = at.AddHours(1 + _rng.NextDouble() * 30);

                if ((answer is DisputeResponse.CustomerConfirmedRefusal or DisputeResponse.CustomerDeniedRefusal) && answerAt <= Now)
                {
                    dispute.Response = answer;
                    dispute.RespondedAt = answerAt;
                    dispute.CustomerComment = answer == DisputeResponse.CustomerDeniedRefusal
                        ? DenialComments[_rng.Next(DenialComments.Length)]
                        : (_rng.NextDouble() < 0.4 ? "Sorry, I changed my mind." : null);
                }
                else if (Now >= expires)
                {
                    dispute.Response = DisputeResponse.Expired; // unanswered in time
                }
                attempt.Dispute = dispute;
            }

            order.DeliveryAttempts.Add(attempt);
        }

        /// <summary>R9: reserve on confirmation. False when stock is short (the agent then cancels).</summary>
        private static bool Reserve(Order order)
        {
            if (order.Items.Any(i => i.Product.Stock < i.Quantity))
            {
                return false;
            }
            foreach (var i in order.Items)
            {
                i.Product.Stock -= i.Quantity;
            }
            return true;
        }

        private static void Restore(Order order)
        {
            foreach (var i in order.Items)
            {
                i.Product.Stock += i.Quantity;
            }
        }

        /// <summary>R8 with the same calculator and options as RiskService, from the orders played so far.</summary>
        private Order Scored(Order order)
        {
            var o = _s.Risk;
            var mine = _done.Where(d => d.Customer == order.Customer).ToList();
            var productIds = order.Items.Select(i => i.ProductId).ToHashSet();

            var refusalSince = order.CreatedAt.AddDays(-o.VerifiedRefusalDays);
            var verifiedRefusals = mine.SelectMany(d => d.DeliveryAttempts).Count(a =>
                a.Outcome == DeliveryOutcome.Refused
                && a.AttemptedAt >= refusalSince && a.AttemptedAt < order.CreatedAt
                && a.Dispute is { Response: DisputeResponse.CustomerConfirmedRefusal or DisputeResponse.Expired });

            var duplicateOf = mine
                .Where(d => d.Status != OrderStatus.Cancelled
                            && d.CreatedAt >= order.CreatedAt.AddHours(-_s.Business.DuplicateFlagHours)
                            && d.CreatedAt <= order.CreatedAt
                            && d.Items.Any(i => productIds.Contains(i.ProductId)))
                .OrderByDescending(d => d.CreatedAt)
                .Select(d => d.OrderNo)
                .FirstOrDefault();

            var rtoSince = order.CreatedAt.AddDays(-o.AreaRtoDays);
            var areaParcels = _done.Where(d => d.AreaId == order.AreaId && d.CreatedAt >= rtoSince
                && d.Status is OrderStatus.Dispatched or OrderStatus.Delivered or OrderStatus.Returned).ToList();
            double? areaRto = areaParcels.Count >= o.AreaRtoMinDispatched
                ? 100.0 * areaParcels.Count(d => d.Status == OrderStatus.Returned) / areaParcels.Count
                : null;

            var result = RiskCalculator.Calculate(new RiskFacts
            {
                VerifiedRefusals = verifiedRefusals,
                DuplicateOfOrderNo = duplicateOf,
                AddressLine = order.AddressLine,
                Landmark = order.Landmark,
                IsNewCustomer = !mine.Any(d => d.Status == OrderStatus.Delivered),
                OrderTotal = order.Total,
                AreaName = order.Area.Name,
                AreaRtoPercent = areaRto,
                UnreachableAttempts = order.VerificationAttempts.Count(v => v.Outcome == VerificationOutcome.Unreachable),
            }, o);

            order.RiskScore = result.Score;
            order.RiskLevel = result.Level;
            order.RiskReasons = result.ReasonsText;
            return order;
        }

        // ---------------------------------------------------------- customers, times, slots

        private List<Customer> MakeCustomers(int count)
        {
            var phones = new HashSet<string>();
            if (_w.LoginCustomer is not null)
            {
                phones.Add(_w.LoginCustomer.Phone);
            }

            var list = new List<Customer>();
            while (list.Count < count)
            {
                var phone = Prefixes[_rng.Next(Prefixes.Length)] + _rng.Next(1_000_000, 10_000_000).ToString("D7");
                var name = $"{FirstNames[_rng.Next(FirstNames.Length)]} {LastNames[_rng.Next(LastNames.Length)]}";
                if (!phones.Add(phone))
                {
                    continue;
                }

                var customer = new Customer { FullName = name, Phone = phone };
                _homes[customer] = new Home(PickArea(), RandomAddress(), Landmarks[_rng.Next(Landmarks.Length)]);
                list.Add(customer);
            }
            return list;
        }

        private Area PickArea()
        {
            var weighted = _w.Areas.Select(a => (a.Area, Weight: AreaWeights.GetValueOrDefault(a.Area.Name, 8))).ToList();
            var roll = _rng.Next(weighted.Sum(x => x.Weight));
            foreach (var (area, weight) in weighted)
            {
                if (roll < weight)
                {
                    return area;
                }
                roll -= weight;
            }
            return weighted[^1].Area;
        }

        /// <summary>Mostly full addresses; about 1 in 12 is too short (an R8 risk reason).</summary>
        private string RandomAddress() => _rng.NextDouble() < 0.08
            ? $"House {_rng.Next(1, 400)}"
            : $"House {_rng.Next(1, 400)}, Street {_rng.Next(1, 40)}, Block {(char)('A' + _rng.Next(8))}";

        /// <summary>A time between 9 am and 10 pm Pakistan time on one of the last N days, never in the future.</summary>
        private DateTime RandomTime()
        {
            var today = PakistanTime.FromUtc(Now).Date;
            var local = today.AddDays(-_rng.Next(_s.Days)).AddMinutes(_rng.Next(9 * 60, 22 * 60));
            var utc = DateTime.SpecifyKind(local - PakistanTime.Offset, DateTimeKind.Utc);
            return utc <= Now.AddMinutes(-20) ? utc : Now.AddMinutes(-_rng.Next(20, 240));
        }

        private Slot MakeSlot(Customer customer, DateTime createdAt, CallPlan? plan, DeliveryPlan? delivery = null, Timing? timing = null)
        {
            var home = _homes[customer];
            var r = _rng.NextDouble();
            var source = r < 0.30 ? OrderSource.WhatsApp
                : r < 0.50 ? OrderSource.Instagram
                : r < 0.65 ? OrderSource.Facebook
                : r < 0.85 ? OrderSource.Website
                : OrderSource.Phone;

            var lines = _rng.NextDouble() switch { < 0.70 => 1, < 0.95 => 2, _ => 3 };
            var items = _w.Products.OrderBy(_ => _rng.Next()).Take(lines)
                .Select(p => (p, _rng.NextDouble() < 0.85 ? 1 : 2))
                .ToList();

            return new Slot
            {
                Customer = customer,
                Area = home.Area,
                AddressLine = home.AddressLine,
                Landmark = home.Landmark,
                CreatedAt = createdAt,
                Source = source,
                Items = items,
                PaysAdvance = source == OrderSource.Website && _rng.NextDouble() < 0.35,
                Calls = plan,
                Delivery = delivery,
                Timing = timing ?? new Timing(),
            };
        }

        /// <summary>
        /// The demo customer (Zainab) gets a story to show in the viva: an old delivered order, a refusal she
        /// denied that was then delivered, a refusal from this morning still waiting for her answer, and a new order.
        /// </summary>
        private IEnumerable<Slot> ScriptedForLoginCustomer()
        {
            var c = _w.LoginCustomer;
            if (c is null)
            {
                yield break;
            }

            var area = _w.Areas.Select(a => a.Area).FirstOrDefault(a => a.Name == "Gulberg") ?? _w.Areas[0].Area;
            _homes[c] = new Home(area, "House 27, Street 4, Block C, Gulberg III", "Near Hafeez Centre");
            var confirmed = new CallPlan(0, VerificationOutcome.Confirmed);

            yield return MakeSlot(c, Now.AddDays(-20).AddHours(-2), confirmed,
                new DeliveryPlan(DeliveryOutcome.Delivered, false, DisputeResponse.Pending, false, DeliveryOutcome.Delivered, DisputeResponse.Pending));

            yield return MakeSlot(c, Now.AddDays(-9), confirmed,
                new DeliveryPlan(DeliveryOutcome.Refused, true, DisputeResponse.CustomerDeniedRefusal, true, DeliveryOutcome.Delivered, DisputeResponse.Pending));

            // Refused about 3 hours ago: dispute still open, parcel waiting for a reattempt.
            yield return MakeSlot(c, Now.AddHours(-30), confirmed,
                new DeliveryPlan(DeliveryOutcome.Refused, false, DisputeResponse.Expired, false, DeliveryOutcome.Delivered, DisputeResponse.Pending),
                new Timing(Assign: 0.25, CallGap: 1, Dispatch: 20, Attempt: 5.5));

            // Placed two hours ago: assigned to an agent, not called yet.
            yield return MakeSlot(c, Now.AddHours(-2), confirmed, timing: new Timing(Assign: 0.5, CallGap: 3));
        }
    }
}
