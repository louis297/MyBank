# What the stand-ins for dotnet, aspire and curl share (MG7 R18). Each is called through a link in the folder of one test, which holds:
#
#   calls        one JSON line for each call when it begins, and one when it ends
#   on/<key>     what the test adds to a call: shell text that is read after the stand-in has done its work
#   secrets/     the values that `aspire secret get` gives, one file for each
#   package/     what the verb `package` writes
#   stopped-*    the hosts that are stopped
tools="${0%/*}"
arguments=("$@")
status=0

# begin <key> [method, url, credential and body of a request]: notes the call, with every variable of a setting that the script gave it.
begin() {
  key="$1"
  jq -nc --arg tool "${0##*/}" --arg key "$key" --arg folder "$PWD" \
    --arg method "${2:-}" --arg url "${3:-}" --arg credential "${4:-}" --arg body "${5:-}" '
    {event: "begin", tool: $tool, key: $key, folder: $folder, arguments: $ARGS.positional,
     variables: ($ENV | with_entries(select(.key | test("^(ConnectionStrings|Fineract|Bank|Migration|Core)__"; "i")))),
     method: $method, url: $url, credential: $credential, body: $body}' \
    --args -- "${arguments[@]}" >> "$tools/calls"
}

# What the test says of this call. It may set `status`, write more, or wait.
as_the_test_says() {
  if [ -e "$tools/on/$key" ]; then
    . "$tools/on/$key"
  fi
}

end() {
  echo '{"event":"end"}' >> "$tools/calls"
  exit "$status"
}
