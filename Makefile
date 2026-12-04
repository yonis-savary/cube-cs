COMPOSE ?= docker compose

DOCKER_DOTNET = docker run --rm -u $$(id -u):$$(id -g) \
	-e HOME=/tmp -e DOTNET_CLI_TELEMETRY_OPTOUT=1 -e DOTNET_NOLOGO=1 \
	-e NUGET_PACKAGES=/src/.nuget/packages \
	-v $(CURDIR):/src -w /src

DOTNET ?= $(DOCKER_DOTNET) mcr.microsoft.com/dotnet/sdk:10.0 dotnet

# The test container reaches the compose services through the ports they publish on the host
DOTNET_WITH_SERVICES ?= $(DOCKER_DOTNET) --network host \
	-e CUBE_TEST_DATABASES=1 \
	-e CUBE_TEST_MYSQL_PORT -e CUBE_TEST_POSTGRES_PORT -e CUBE_TEST_REDIS_PORT -e CUBE_TEST_DATABASE_PASSWORD \
	mcr.microsoft.com/dotnet/sdk:10.0 dotnet

TEST_ARGUMENTS = test --solution Cube.slnx $(if $(filter),--filter-class '*$(filter)*' --ignore-exit-code 8)

build:
	$(DOTNET) build Cube.slnx

test: services
	$(DOTNET_WITH_SERVICES) $(TEST_ARGUMENTS)

test-unit:
	$(DOTNET) $(TEST_ARGUMENTS)

test-install:
	$(DOCKER_DOTNET) mcr.microsoft.com/dotnet/sdk:10.0 bash install-test/run.sh

services:
	$(COMPOSE) up -d --wait mysql postgres redis

services-down:
	$(COMPOSE) down

clean:
	rm -rf Cube/bin Cube/obj Cube.IntegrationApp/bin Cube.IntegrationApp/obj Cube.IntegrationApp.Tests/bin Cube.IntegrationApp.Tests/obj Cube.Testing/bin Cube.Testing/obj Cube.Tests/bin Cube.Tests/obj

.PHONY: build test test-unit test-install services services-down clean
