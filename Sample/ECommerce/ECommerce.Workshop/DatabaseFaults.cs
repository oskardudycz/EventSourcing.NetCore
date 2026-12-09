using System.Collections.Concurrent;
using Npgsql;

namespace ECommerce.Workshop;

public class DatabaseFaults(NpgsqlDataSource database, string orderStatuses)
{
    public enum Fault
    {
        CommitOfTheCapturedPaymentInTheOrderStatusFailsOnce
    }

    private readonly ConcurrentDictionary<string, ConcurrentDictionary<Fault, bool>> switchedOn = new();

    public void SwitchOnForCustomer(string customerId, Fault fault)
    {
        var customer = Guid.Parse(customerId);
        var name = NamedFor(customer);

        Execute("""
                create or replace function serialization_fails_once() returns trigger language plpgsql as $$
                begin
                  if nextval(tg_argv[0]::regclass) = 1 then
                    raise exception 'could not serialize access due to read/write dependencies among transactions'
                      using errcode = 'serialization_failure';
                  end if;
                  return null;
                end $$
                """);
        Execute($"drop trigger if exists {name} on {orderStatuses}");
        Execute($"drop sequence if exists {name}");
        Execute($"create sequence {name}");
        Execute($"""
                 create constraint trigger {name} after update on {orderStatuses}
                 deferrable initially deferred for each row
                 when (new.data->>'CustomerId' = '{customer}' and new.data->>'Payment' = 'Captured'
                       and old.data->>'Payment' <> 'Captured')
                 execute function serialization_fails_once('{name}')
                 """);
        switchedOn.GetOrAdd(customerId, _ => new ConcurrentDictionary<Fault, bool>())[fault] = true;
    }

    public void SwitchOffForCustomer(string customerId, Fault fault)
    {
        var name = NamedFor(Guid.Parse(customerId));

        Execute($"drop trigger if exists {name} on {orderStatuses}");
        Execute($"drop sequence if exists {name}");
        if (switchedOn.TryGetValue(customerId, out var faults))
            faults.TryRemove(fault, out _);
    }

    public bool IsOnForCustomer(string customerId, Fault fault) =>
        switchedOn.TryGetValue(customerId, out var faults) && faults.ContainsKey(fault);

    private void Execute(string sql)
    {
        using var command = database.CreateCommand(sql);
        command.ExecuteNonQuery();
    }

    private static string NamedFor(Guid customer) =>
        "serialization_fails_once_" + customer.ToString().Replace('-', '_');
}
