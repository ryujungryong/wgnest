namespace Wgnest.Network.Dns;

public sealed class DnsManager : IDnsManager
{
    private readonly INrptRuleApi _rules;
    private readonly IRnptRecordStore _recordStore;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public DnsManager()
        : this(new WmiNrptRuleApi(), new RegistryNrptRecordStore())
    {
    }

    internal DnsManager(INrptRuleApi rules, IRnptRecordStore recordStore)
    {
        _rules = rules;
        _recordStore = recordStore;
    }

    public async Task ApplyAsync(
        DnsConfiguration configuration,
        CancellationToken cancellationToken = default)
    {
        configuration.Validate();

        if (!string.Equals(configuration.Namespace.Trim(), ".", StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "NRPT must be installed as a catch-all rule with namespace '.'; " +
                "a narrower namespace would allow DNS leaks.",
                nameof(configuration));
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Recover a pending record left by a killed process before adding rules.
            ReclaimRecorded();

            var marker = Guid.NewGuid().ToString("N");
            var specs = NrptRuleBuilder.Build(configuration, marker);
            var records = new List<NrptRuleRecord>(specs.Count);

            try
            {
                foreach (var spec in specs)
                {
                    var pending = new NrptRuleRecord(
                        Name: null,
                        spec.Namespace,
                        spec.DisplayName,
                        spec.Comment,
                        spec.IsExemption);

                    records.Add(pending);

                    // Pending record first: if the process dies after Add returns,
                    // the next start can find the rule by its marker and remove it.
                    _recordStore.Save(records);

                    var name = _rules.AddRule(spec);
                    records[^1] = pending with { Name = name };
                    _recordStore.Save(records);
                }

                VerifyApplied(specs);
            }
            catch (Exception applyFailure)
            {
                var survivors = ReclaimRecords(_recordStore.Load());
                _recordStore.Save(survivors);

                if (survivors.Count > 0)
                {
                    throw new NrptConfigurationException(
                        "NRPT installation failed and rollback could not remove every rule. " +
                        $"Survivors: {string.Join(", ", survivors.Select(Describe))}.",
                        new AggregateException(applyFailure));
                }

                throw new NrptConfigurationException(
                    "NRPT installation failed; the partial rules were removed.",
                    applyFailure);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task ReclaimAsync(CancellationToken cancellationToken = default)
    {
        // Teardown is deliberately not cancellable: a leftover catch-all NRPT
        // rule points every query at an unreachable tunnel DNS server.
        _ = cancellationToken;
        await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            ReclaimRecorded();
        }
        finally
        {
            _gate.Release();
        }
    }

    private void ReclaimRecorded()
    {
        var records = _recordStore.Load();
        if (records.Count == 0)
        {
            _recordStore.Save([]);
            return;
        }

        var survivors = ReclaimRecords(records);
        _recordStore.Save(survivors);

        if (survivors.Count > 0)
        {
            throw new NrptReclaimException(
                "NRPT reclamation left rules in place: " +
                $"{string.Join(", ", survivors.Select(Describe))}.",
                survivors.Select(Describe).ToArray());
        }

    }

    private List<NrptRuleRecord> ReclaimRecords(IReadOnlyList<NrptRuleRecord> records)
    {
        var survivors = new List<NrptRuleRecord>();

        IReadOnlyList<NrptLiveRule> live;
        try
        {
            live = _rules.ListRules();
        }
        catch (Exception listFailure)
        {
            NetworkLog.Warning($"Cannot list NRPT rules while reclaiming: {listFailure.Message}");
            survivors.AddRange(records);
            return survivors;
        }

        foreach (var record in records)
        {
            if (!record.IsPending)
            {
                var active = live.FirstOrDefault(
                    rule => string.Equals(rule.Name, record.Name, StringComparison.OrdinalIgnoreCase));

                if (active is null)
                {
                    continue;
                }

                if (!MatchesMarker(active, record))
                {
                    NetworkLog.Warning(
                        $"NRPT rule {record.Name} no longer matches the recorded tuple; " +
                        "leaving it in place instead of deleting a rule Wgnest does not own.");
                    survivors.Add(record);
                    continue;
                }

                if (!RemoveWithRetry(active.Name))
                {
                    survivors.Add(record);
                }

                continue;
            }

            // Pending record: the process died between Add and recording its name.
            // Delete only rules carrying the exact marker tuple written before Add.
            var matches = live
                .Where(rule => MatchesMarker(rule, record))
                .ToArray();

            var allRemoved = true;
            foreach (var match in matches)
            {
                if (!RemoveWithRetry(match.Name))
                {
                    allRemoved = false;
                }
            }

            if (!allRemoved)
            {
                survivors.Add(record);
            }
        }

        return survivors;
    }

    private bool RemoveWithRetry(string name)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                _rules.RemoveRule(name);
                return true;
            }
            catch (Exception removeFailure)
            {
                NetworkLog.Warning(
                    $"Removing NRPT rule {name} failed (attempt {attempt + 1}/2): " +
                    removeFailure.Message);

                try
                {
                    var stillPresent = _rules
                        .ListRules()
                        .Any(rule => string.Equals(rule.Name, name, StringComparison.OrdinalIgnoreCase));

                    if (!stillPresent)
                    {
                        return true;
                    }
                }
                catch (Exception listFailure)
                {
                    NetworkLog.Warning(
                        $"Could not verify NRPT rule {name} after a failed removal: " +
                        listFailure.Message);
                }

                if (attempt == 0)
                {
                    // Teardown must complete even when the caller cancelled.
                    Thread.Sleep(TimeSpan.FromMilliseconds(100));
                }
            }
        }

        return false;
    }

    private void VerifyApplied(IReadOnlyList<NrptRuleSpec> specs)
    {
        var live = _rules.ListRules();

        foreach (var spec in specs)
        {
            var matches = live
                .Where(rule =>
                    string.Equals(
                        SafeNormalize(rule.Namespace),
                        SafeNormalize(spec.Namespace),
                        StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(rule.Comment, spec.Comment, StringComparison.Ordinal))
                .ToArray();

            if (matches.Length == 0)
            {
                throw new NrptConfigurationException(
                    $"NRPT rule for '{spec.Namespace}' is missing after installation.");
            }

            if (spec.IsExemption)
            {
                continue;
            }

            var expected = spec.NameServers
                .Select(server => server.ToString())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var actual = matches
                .SelectMany(rule => rule.NameServers)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (!expected.SequenceEqual(actual, StringComparer.OrdinalIgnoreCase))
            {
                throw new NrptConfigurationException(
                    $"NRPT rule for '{spec.Namespace}' has servers " +
                    $"[{string.Join(", ", actual)}], expected [{string.Join(", ", expected)}].");
            }
        }
    }

    private static bool MatchesMarker(NrptLiveRule live, NrptRuleRecord record)
        => string.Equals(SafeNormalize(live.Namespace), SafeNormalize(record.Namespace), StringComparison.OrdinalIgnoreCase)
            && string.Equals(live.Comment, record.Comment, StringComparison.Ordinal)
            && string.Equals(live.DisplayName, record.DisplayName, StringComparison.Ordinal);

    private static string SafeNormalize(string value)
    {
        try
        {
            return NrptRuleBuilder.NormalizeNamespace(value);
        }
        catch (ArgumentException)
        {
            return value;
        }
    }

    private static string Describe(NrptRuleRecord record)
        => record.Name ?? $"{record.Namespace} ({record.DisplayName})";
}
