## Search performance budget (RP.1.14): FAILED

1,000,000 synthetic recipes (library v4, seed 1314); gate p95 < 300 ms on the **steady** stage. 12 logical processors, Unix 27.2.1.
Indexing took 3.7 minutes.
- **6.37% of requests failed; at most 0.1% may.**

| Stage | Rate | Requests | Errors | Empty | p50 ms | p95 ms | p99 ms | max ms | max send lag ms |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| steady | 20/s | 6,000 of 6,000 | 382 | 11 | 27.1 | 198.5 | 352.5 | 1988.1 | 118.3 |
| headroom | 50/s | 3,000 of 3,000 | 2217 | 2 | 23.3 | 224.2 | 1191.0 | 2016.0 | 390.9 |
| engine-processing | 20/s | 1,200 of 1,200 | 112 | 4 | 929.0 | 5633.0 | 54324.0 | 58627.0 | 238.1 |

By kind of search, steady stage:

| Kind | Requests | Found nothing | p50 ms | p95 ms |
| --- | ---: | ---: | ---: | ---: |
| browse | 223 | 0 | 5.2 | 17.3 |
| deep-page | 169 | 0 | 75.0 | 576.8 |
| facets | 592 | 0 | 13.7 | 88.7 |
| ingredients | 514 | 0 | 27.3 | 116.7 |
| no-match | 300 | 300 | 2.9 | 7.6 |
| one-word | 1,351 | 0 | 15.7 | 82.0 |
| several-words | 473 | 0 | 90.1 | 280.5 |
| synonym | 607 | 0 | 54.1 | 206.3 |
| two-words | 1,145 | 0 | 62.3 | 230.5 |
| typo | 626 | 11 | 13.2 | 87.0 |
