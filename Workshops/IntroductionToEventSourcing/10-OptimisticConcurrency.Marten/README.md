# Exercise 10 - Optimistic Concurrency with Marten

The shopping cart endpoints currently read and append events without checking the stream version. Add optimistic concurrency so that two writers cannot overwrite each other's changes.

Use the `If-Match` request header as the expected stream version. The header contains a weak ETag such as `W/"2"`. The helpers in `Core/Http/ETagExtensions.cs` parse and format this value.

For each shopping cart API variation (immutable, mixed, and mutable):

1. Return the current stream version in the response `ETag` after opening or reading a cart.
2. Parse `If-Match` and pass the expected version to `DocumentSession.Events.WriteToAggregate<T>` when updating a cart.
3. Return the new stream version in `ETag` after a successful command. A command can append more than one event, so calculate the new version from the expected version and the number of appended events.
4. Check that a stale expected version is rejected and mapped to `409 Conflict`, while a current version succeeds.

Marten uses a one-based stream version. Opening a stream with one event produces version `1`, and the first product-item update in the tests therefore sends `If-Match: W/"1"` and returns `ETag: W/"2"`.

The tests in `10-OptimisticConcurrency.Marten.Tests/ShoppingCarts` show the expected request versions, response ETags, and status codes. Run them against Postgres as described in the [workshop instructions](../README.md#running).
