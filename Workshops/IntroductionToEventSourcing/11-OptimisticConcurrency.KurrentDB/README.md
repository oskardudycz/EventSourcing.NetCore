# Exercise 11 - Optimistic Concurrency with KurrentDB

The shopping cart endpoints currently append with `StreamState.Any`, so every update is accepted regardless of concurrent changes. Add expected-revision checks using the `If-Match` request header.

For each shopping cart API variation (immutable, mixed, and mutable):

1. Return the current stream revision in the response `ETag` after opening or reading a cart. `AggregateStream` must expose the revision of the last read event as well as the aggregate.
2. Parse `If-Match` into a KurrentDB `StreamState` and pass it to `AppendToStreamAsync` instead of `StreamState.Any`. Add an HTTP ETag helper similar to the one used in the Marten exercise.
3. Return the next expected stream revision in `ETag` after a successful command.
4. Check that a stale revision is rejected and mapped to `409 Conflict`, while a current revision succeeds.

KurrentDB stream revisions are zero-based. Opening a stream with one event produces revision `0`, and the first product-item update in the tests therefore sends `If-Match: W/"0"` and returns `ETag: W/"1"`. For a missing stream, the tests use version `-1`, which maps to `StreamState.NoStream`.

The tests in `11-OptimisticConcurrency.KurrentDB.Tests/ShoppingCarts` show the expected request revisions, response ETags, and status codes. Run them against KurrentDB as described in the [workshop instructions](../README.md#running).
