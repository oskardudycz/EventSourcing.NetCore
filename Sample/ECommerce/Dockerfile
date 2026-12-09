ARG dotnet_version=10.0
########################################
#  First stage of multistage build
########################################
#  Use Build image with label `builder
#  The build context is the repository root,
#  as the apps reference the Core projects
########################################
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:${dotnet_version}-alpine AS builder
# Project file name, mandatory parameter, e.g. Carts.Api
ARG project_name
ARG TARGETARCH

# Setup working directory for project
WORKDIR /app

COPY . ./

# Restore nuget packages and publish the project with Release configuration
RUN --mount=type=cache,id=nuget,target=/root/.nuget/packages,sharing=locked \
    project=$(find Sample/ECommerce -name "${project_name}.csproj") \
    && test -n "$project" \
    && dotnet publish "$project" --configuration Release --arch "$TARGETARCH" --output /app/out

########################################
#  Second stage of multistage build
########################################
#  Use other build image as the final one
#    that won't have source codes
########################################
FROM mcr.microsoft.com/dotnet/aspnet:${dotnet_version}-alpine
ARG project_name

# Setup working directory for project
WORKDIR /app

# Copy published in previous stage binaries
# from the `builder` image
COPY --from=builder /app/out .

ENV ASPNETCORE_ENVIRONMENT=Production
ENV ASPNETCORE_HTTP_PORTS=8080
ENV PROJECT_DLL="${project_name}.dll"
EXPOSE 8080

# sets entry point command to automatically
# run application on `docker run`
ENTRYPOINT dotnet $PROJECT_DLL
