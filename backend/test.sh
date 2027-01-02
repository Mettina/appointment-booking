#!/usr/bin/env bash
# End-to-end test. Start the API first, then run:  bash test.sh
BASE=http://localhost:5173
RUN=$(date +%s)
DAY=$(date -u -d "next monday" +%Y-%m-%d)
PASS=0; FAIL=0

req() { # METHOD PATH TOKEN JSON
  local args=(-s -w $'\n%{http_code}' -X "$1" "$BASE$2")
  [ -n "$3" ] && args+=(-H "Authorization: Bearer $3")
  [ -n "$4" ] && args+=(-H "Content-Type: application/json" -d "$4")
  local out; out=$(curl "${args[@]}")
  CODE=${out##*$'\n'}; BODY=${out%$'\n'*}
}
get()   { echo "$BODY" | grep -o "\"$1\":\"[^\"]*\"" | head -1 | cut -d'"' -f4; }
count() { echo "$BODY" | grep -o 'T[0-9][0-9]:[0-9][0-9]' | wc -l | tr -d ' '; }
check() { # NAME EXPECTED ACTUAL
  if [ "$2" = "$3" ]; then echo "PASS  $1"; PASS=$((PASS+1))
  else echo "FAIL  $1 (expected $2, got $3)"; echo "      $BODY"; FAIL=$((FAIL+1)); fi
}
signup() { # EMAIL NAME ROLE -> sets USER_ID and TOKEN
  req POST /api/auth/register "" "{\"fullName\":\"$2\",\"email\":\"$1\",\"password\":\"Test12345\",\"confirmPassword\":\"Test12345\",\"role\":\"$3\"}"
  USER_ID=$(get id)
  req POST /api/auth/verify-email "" "{\"token\":\"$(get emailVerificationToken)\"}"
  req POST /api/auth/login "" "{\"email\":\"$1\",\"password\":\"Test12345\"}"
  TOKEN=$(get accessToken)
  [ -n "$TOKEN" ] || { echo "Could not sign up $3: $CODE $BODY"; exit 1; }
}

curl -s -o /dev/null "$BASE/api/categories" || { echo "The API is not running on $BASE"; exit 1; }

# Setup
req POST /api/auth/login "" '{"email":"admin@test.com","password":"Admin12345"}'
ADMIN=$(get accessToken); ADMIN_ID=$(get id)
[ -n "$ADMIN" ] || { echo "Admin login failed. Start the API with Admin__Email and Admin__Password."; exit 1; }
req POST /api/admin/categories "$ADMIN" "{\"name\":\"Hair $RUN\",\"description\":\"Hair\"}"
CATEGORY=$(get id)
signup "sara$RUN@test.com" "Sara Provider" Provider;  SARA=$TOKEN; SARA_ID=$USER_ID
signup "abel$RUN@test.com" "Abel Customer" Customer;  ABEL=$TOKEN; ABEL_ID=$USER_ID
req POST "/api/providers/$SARA_ID/services" "$SARA" "{\"categoryId\":\"$CATEGORY\",\"name\":\"Haircut\",\"description\":\"Basic\",\"durationMinutes\":60,\"price\":300}"
SERVICE=$(get id)
req PUT "/api/providers/$SARA_ID/availability/weekly" "$SARA" '{"timeZoneId":"Africa/Nairobi","windows":[{"day":"Monday","startTime":"09:00","endTime":"12:00"}]}'
check "Setup: weekly hours saved" 200 "$CODE"
SLOTS="/api/providers/$SARA_ID/services/$SERVICE/slots?date=$DAY"

# CORS
HEADERS=$(curl -s -D - -o /dev/null -X OPTIONS "$BASE/api/providers" -H "Origin: http://localhost:3000" -H "Access-Control-Request-Method: GET")
BODY=$HEADERS
check "1. CORS allows the frontend" 1 "$(echo "$HEADERS" | grep -ci 'access-control-allow-origin')"

# Slots, providers, booking
req GET "$SLOTS" "$ABEL";   check "2. Five free slots" 5 "$(count)"
req GET /api/providers "$ABEL"; check "3. Provider list" 200 "$CODE"
req POST /api/appointments "$ABEL" "{\"providerId\":\"$SARA_ID\",\"serviceId\":\"$SERVICE\",\"startsAtUtc\":\"${DAY}T07:00:00Z\"}"
check "Booking created" 201 "$CODE"; APPT=$(get id)
req GET "$SLOTS" "$ABEL";   check "2. Booked time removed (2 slots left)" 2 "$(count)"

# Rules
req POST "/api/providers/$SARA_ID/appointments/$APPT/confirm" "$SARA"; check "Provider confirms" 200 "$CODE"
req POST "/api/providers/$SARA_ID/appointments/$APPT/complete" "$SARA"; check "4. Cannot complete a future appointment" 409 "$CODE"
req PUT "/api/appointments/$APPT/reschedule" "$ABEL" "{\"startsAtUtc\":\"${DAY}T08:00:00Z\"}"
check "5. Rescheduled goes back to pending" pending "$(get status)"
req DELETE "/api/providers/$SARA_ID/services/$SERVICE" "$SARA"; check "6. Cannot delete a service in use" 409 "$CODE"
req POST "/api/providers/$SARA_ID/availability/blocked-periods" "$SARA" "{\"startsAt\":\"${DAY}T08:00:00Z\",\"endsAt\":\"${DAY}T09:00:00Z\",\"reason\":\"Lunch\"}"
check "7. Cannot block a booked time" 409 "$CODE"
req PUT "/api/admin/users/$ADMIN_ID/role" "$ADMIN" '{"role":"Customer"}'; check "8. Admin cannot change own role" 409 "$CODE"

# Step 2
req POST "/api/providers/$SARA_ID/services" "$SARA" "{\"categoryId\":\"$CATEGORY\",\"name\":\"Massage\",\"description\":\"Relax\",\"durationMinutes\":60,\"price\":400}"
req POST /api/assistant/search "$ABEL" '{"message":"I need a haircut"}'
check "AI search ignores short words" 0 "$(echo "$BODY" | grep -c '"name":"Massage"')"
req PUT "/api/admin/users/$ABEL_ID/status" "$ADMIN" '{"isActive":false}'
req GET /api/providers "$ABEL"; check "Deactivated user is blocked at once" 401 "$CODE"
for i in $(seq 1 11); do req POST /api/auth/login "" '{"email":"nobody@test.com","password":"wrong-password"}'; done
check "Too many login tries are stopped" 429 "$CODE"

echo; echo "Passed: $PASS   Failed: $FAIL"
