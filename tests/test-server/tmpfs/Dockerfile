# The pinned SQL Server image with nodirect.c loaded before every other library, so that the server can keep
# its files on tmpfs (SK2 R29). tests/test-server/start.sh builds it with SQLSERVER_IMAGE set to the image that
# database/sqlserver-image names. Microsoft does not support this. Test data only; never in CI.
ARG SQLSERVER_IMAGE

# The same release of Ubuntu as the SQL Server 2022 image, so the library needs no newer C library than it has.
FROM ubuntu:22.04 AS build
RUN apt-get update \
    && apt-get install --yes --no-install-recommends gcc libc6-dev \
    && rm -rf /var/lib/apt/lists/*
COPY nodirect.c /build/nodirect.c
RUN gcc -shared -fPIC -O2 -Wall -Wextra -Werror -o /build/nodirect.so /build/nodirect.c -ldl

FROM ${SQLSERVER_IMAGE}
COPY --from=build /build/nodirect.so /usr/local/lib/nodirect.so
ENV LD_PRELOAD=/usr/local/lib/nodirect.so
